# Cumbuca: regras de negócio

Sistema de gestão e análise do Restaurante Universitário (RU) da UFERSA, trabalho de
Desenvolvimento de Aplicações Web (Prof. Walber José Adriano Silva). O objetivo não é só
CRUD: é transformar produção, consumo, pagamentos e feedbacks em indicadores que ajudem a
decidir **quanto produzir** e **onde estão as perdas**.

Este documento descreve as regras como estão implementadas. Ao mudar uma regra no código,
atualize-o junto.

- API (.NET 8, DDD + CQRS): este repositório, `cumbuca-api`
- Front (Angular): repositório `cumbuca-web`
- Infra AWS (Learner Lab): [`aws/DEPLOY.md`](../aws/DEPLOY.md)

---

## 1. Perfis e acesso

O login é feito pelo **Cognito (Hosted UI)**, num único User Pool, de duas formas. O sistema
não guarda senha (ela fica no Cognito). O front envia o **ID token** do Cognito
(`Authorization: Bearer`), e a API valida o emissor (User Pool) e a audiência (App client).

| Perfil | Como é definido | Pode (front) | Pode (API) |
|---|---|---|---|
| **Funcionário** (administrador) | login com **e-mail e senha** (conta criada em `POST /api/cadastro`) | dashboard, Calendário (atribuir cardápios, ver reservas, fechar dias), Cardápios, Pratos, Feedbacks (status e respostas), Avisos, Administração (funcionários, alunos, restaurante), **chat do assistente** (botão flutuante) | dashboard, calendário, dias sem funcionamento, cardápios, pratos, produção, caixa, consumos, estudantes, funcionários (consulta), dados do restaurante, feedbacks (consultar, mudar status e responder), avisos, auditoria |
| **Estudante** | login com **Google** e e-mail cujo domínio é `ufersa.edu.br` ou termina em `.ufersa.edu.br`, escolhendo "estudante do campus" no primeiro acesso | Calendário (ver e reservar), Feedback | ver o calendário com os cardápios e alergênicos, **reservar** as próximas refeições, **avaliar a refeição servida**, mandar **feedback geral** sobre o RU, ver os próprios feedbacks (com as respostas) e os avisos |
| **Visitante federado** (`visitante`) | login com **Google** institucional (mesmo domínio), escolhendo "visitante federado" no primeiro acesso: servidor, professor, convidado de outro campus | Calendário (só ver cardápios e alergênicos), avisos, Meu perfil | ver o calendário, os dias sem funcionamento, os avisos e os dados do restaurante; **não reserva nem envia feedback** (403) e não tem cadastro de estudante |
| **Público externo** | não faz login | — | só aparece como consumo registrado pelo funcionário no balcão |
| Google com outro domínio | — | tela "sem acesso" (com o botão "Entrar como funcionário", que sai e abre o login de e-mail e senha) | autenticado, mas sem perfil: **403** em tudo |

- **A forma de login decide o perfil**, não o e-mail (no Google, entre estudante e visitante federado
  quem decide é a pessoa, no primeiro acesso): o ID token de quem entrou pelo Google traz a
  claim `identities` com `providerName: "Google"` (reserva: `cognito:username` começa com
  `google_`); quem não traz é usuário do próprio User Pool, ou seja, funcionário. O perfil é
  recalculado a cada requisição (`UsuarioClaimsTransformation` → `RegistrarAcessoCommand`).
- **O funcionário não avalia a comida.** Só o perfil estudante cria feedback.
- **E-mail único no sistema inteiro**: um e-mail tem uma conta só, por uma forma de login. O
  cadastro com um e-mail já usado devolve 409; um login com um e-mail que já pertence à outra
  forma de login fica sem perfil (motivo `email-em-uso`).
- No **primeiro acesso** pelo Google a API cria o `Usuario` com o **cadastro incompleto** e o
  **perfil por escolher** (`PerfilEscolhidoEm` nulo; até lá o perfil fica `estudante`). A tela
  "Complete seu cadastro" pergunta se a pessoa é **estudante do campus** ou **visitante
  federado**; o estudante informa ali também **matrícula e curso** (o front oferece os cursos do
  campus e "Outro", com o nome digitado). A escolha é feita **uma vez** (depois, a API ignora o
  campo) e o perfil escolhido **não é trocado** pelos logins seguintes. Contas do Google
  anteriores a esta regra ficaram como estudante, com a escolha já feita. O funcionário já nasce
  completo (informa tudo no cadastro).
- **Cadastro incompleto não acessa nada**: as policies exigem a claim
  `cumbuca_cadastro_completo = true` (perfil escolhido, nome e data de nascimento). Só respondem `GET /api/usuarios/me` e
  `PUT /api/usuarios/me/cadastro`. O front manda para a tela "Complete seu cadastro".
- O estudante é ligado ao seu cadastro do RU (`Estudante.UsuarioId`) **pelo e-mail institucional**.
  Se o e-mail não estiver cadastrado como estudante, ele faz login, mas não consegue enviar
  feedback (409).

### Cadastro de funcionário (`POST /api/cadastro`, sem token)
Nome completo, e-mail, data de nascimento e senha, todos obrigatórios.
- **Nome completo**: só letras (com acento), espaço, hífen e apóstrofo, com pelo menos **2
  palavras de 3 letras ou mais** ("Ana de Souza" passa; "Li Wang" não). Até 150 caracteres.
- **E-mail**: formato válido (`algo@dominio.tld`), até 150 caracteres. **Sem confirmação** por
  enquanto: a conta já nasce com o e-mail verificado.
- **Data de nascimento**: entre 01/01/1900 e hoje (UTC-3).
- **Senha**: a política padrão do User Pool (mínimo 8, maiúscula, minúscula, número e símbolo).
- A API cria a conta no Cognito (`AdminCreateUser` sem envio de convite +
  `AdminSetUserPassword` definitiva) e o `Usuario` funcionário no tenant padrão. Se a gravação
  no banco falhar, apaga a conta do Cognito.

### Permissões por rota

| Rota | Acesso |
|---|---|
| `POST /api/cadastro` | anônimo |
| `GET /api/usuarios/me` | qualquer token válido (mesmo sem perfil) |
| `PUT /api/usuarios/me/cadastro` | com perfil, mesmo com o cadastro incompleto |
| `PUT /api/usuarios/me/perfil` (trocar entre estudante e visitante) | estudante ou visitante federado (o funcionário recebe 409) |
| `GET /profile`, `PUT /profile` | funcionário, estudante ou visitante federado (rotas próprias no API Gateway) |
| `GET /api/restaurante` | qualquer usuário logado (o front aplica as cores do restaurante) |
| `PUT /api/restaurante`, `PUT/DELETE /api/restaurante/foto` | funcionário |
| `GET /api/funcionarios`, `GET /api/alunos` | funcionário |
| `GET /api/dashboard` | funcionário |
| `GET /api/calendario`, `/dia/{data}`, `/{id}` | qualquer usuário logado |
| `PUT/DELETE /api/calendario/{data}/{turno}` (atribuir/tirar cardápio), `POST /api/calendario/periodo` (cardápio num intervalo), `PUT /api/calendario/{id}`, `.../producao`, `.../caixa` | funcionário |
| `PUT/DELETE /api/calendario/{id}/reserva` | estudante |
| `GET /api/dias-sem-funcionamento` | qualquer usuário logado |
| `POST/DELETE /api/dias-sem-funcionamento...` | funcionário |
| `/api/cardapios...`, `/api/pratos...`, `GET /api/alergenos` | funcionário |
| `GET /api/avisos` (vigentes) | qualquer usuário logado |
| `GET/POST/DELETE /api/chat` (assistente) | funcionário |
| `GET /api/saude` | aberta (sem login) |
| `GET /api/avisos/todos`, `GET/POST/PUT/DELETE /api/avisos/{id}` | funcionário |
| `/api/estudantes...` | funcionário |
| `/api/consumos...` | funcionário |
| `GET /api/feedbacks`, `GET /api/feedbacks/{id}`, `PATCH /api/feedbacks/{id}/status`, `POST /api/feedbacks/{id}/respostas`, `GET /api/estudantes/{id}/feedbacks` | funcionário |
| `POST /api/feedbacks`, `GET /api/feedbacks/meus` | estudante |
| `GET/PUT/DELETE /api/qrcode` (QR Code de pagamento) | estudante com cadastro no RU (sem ele, 409) |
| `GET /api/categorias-feedback` | qualquer usuário logado |
| `GET /api/auditoria` | funcionário |

"Qualquer usuário logado" inclui o visitante federado. Todas as rotas de dados também exigem o
cadastro concluído.

Respostas: 400 (validação, com os campos), 401 (sem token ou token inválido), 403 (perfil sem
permissão ou cadastro incompleto), 404 (não encontrado), 409 (conflito com o estado atual dos
dados).

### Tenant / restaurante (`Tenant`, tabela `Tenants`)
O Restaurante Universitário atendido. Por enquanto existe **um só**, gravado pela migration
(`HasData`): Id 1, "Restaurante Universitário: Ufersa - Campus Pau dos Ferros", responsável
"Pedro Andrade" (provisório), Pau dos Ferros/RN. **Todo usuário novo entra nele**
(`Tenant.PadraoId`); a divisão entre tenants fica para depois. O funcionário edita tudo em
**Administração > Restaurante** (`PUT /api/restaurante`).

| Campo | Regra |
|---|---|
| Nome | obrigatório, até 150 |
| Responsável | obrigatório, até 150 |
| Endereço | opcional, até 200 |
| Cidade | obrigatória, até 100 |
| UF | obrigatória, uma das 27 siglas (gravada em maiúsculas) |
| Cor principal | `#RRGGBB` (gravada em minúsculas): fundo do menu lateral |
| Cor secundária | `#RRGGBB`: item ativo do menu, botões e links |
| Cor do texto (`CorTexto`) | `#RRGGBB`: texto sobre a principal e a secundária (menu, botões, item ativo); padrão `#ffffff`. Opcional no PUT (sem ela, fica a atual) |
| Logo (`FotoChave`, rota `/foto`) | opcional, no S3; aparece no topo do menu lateral, com o nome, no lugar da do Cumbuca |
| Almoço e janta | horário e preços de cada turno, ver abaixo |

- **Cores**: a principal e a secundária ficam sob a cor do texto, então cada uma precisa de
  **contraste de pelo menos 3:1 com a cor do texto** (cálculo da WCAG, `Tenant.Contraste`). As
  cores do seed são as do tema original (`#1b4535`, `#c2571e` e texto `#ffffff`). O front grava as
  cores nas variáveis CSS `--color-sidebar`, `--color-accent` e `--color-on-brand` (e deriva
  `--color-accent-soft`); as barras de rolagem também seguem o tema.
- **Nome e logo no menu**: o topo do menu lateral mostra a logo e o nome do restaurante (até 3
  linhas; o nome completo fica no `title`). Sem logo, ou com o link vencido, vale a do Cumbuca.
- **Almoço e janta** (`TurnoRestaurante`, owned, colunas `AlmocoAbertura`, `AlmocoFechamento`,
  `AlmocoPrecoAluno`, `AlmocoPrecoVisitante` e as mesmas de `Janta`): **um horário por turno,
  igual em todos os dias** (sem separar por dia da semana), e **quatro preços**: almoço e janta
  do **aluno** e almoço e janta do **visitante** (público externo).
  - Fechamento depois da abertura; o **almoço termina antes de a janta abrir**.
  - Preços maiores que zero, com 2 casas; o do aluno não passa o do visitante. No PUT os quatro
    são obrigatórios. No seed ficam **nulos** (não configurados): até alguém salvar os preços,
    o consumo daquele turno dá 409.
  - O horário vira o da refeição quando um cardápio é atribuído a um dia. Ao mudar o horário de
    um turno, os **dias futuros** (depois de hoje) desse turno ainda sem produção, caixa ou
    consumo passam a usar o novo; hoje e o passado ficam como foram.
  - Seed: almoço 11:00–13:30 e janta 17:00–19:00 (provisório).
- **Logo**: `PUT /api/restaurante/foto` (multipart, campo `foto`; o nome da rota ficou o antigo), JPG, PNG ou WebP até 2 MB, no
  mesmo bucket privado das fotos de perfil (`Perfil:Bucket`), em `tenants/{id}/foto-{data}.{ext}`;
  a anterior é apagada depois que a nova está gravada, e a nova é apagada se a gravação no banco
  falhar. `DELETE /api/restaurante/foto` remove. O GET devolve um link temporário (1 hora).
- Alterar o restaurante avisa os fronts pelo WebSocket (`restaurante-atualizado`), que recarregam
  nome e cores.
- **Usuários e alunos do restaurante**: não são coleções do `Tenant` (agregados se ligam só por
  Id). Cada `Usuario` e `Estudante` tem o `TenantId`; as listas de Administração são
  `GET /api/funcionarios` (usuários com perfil funcionário do tenant) e `GET /api/alunos`.
- **Lista de alunos** (`GET /api/alunos`): junta o **cadastro do RU** (`Estudante`, com
  matrícula, criado pelo próprio aluno no perfil ou pelo funcionário na API) e a **conta**
  (`Usuario` com perfil estudante, criada no primeiro login com Google). Uma linha por aluno:
  os dois ligados (`Estudante.UsuarioId` ou, antes do próximo login, o mesmo e-mail), só o
  cadastro (ainda não entrou) ou **só a conta** (entrou, mas ainda não informou matrícula e
  curso: esses campos, vínculo e subsídio vêm nulos; não envia feedback, não reserva nem
  consome como estudante até informar). A tela mostra "Sem matrícula" e não tem a coluna de
  subsídio.

- `Pratos`, `Cardapios`, `CalendarioRefeicoes`, `Reservas`, `DiasSemFuncionamento`, `Avisos`,
  `Estudantes`, `RegistrosConsumo`, `Feedbacks`, `Usuarios` e `HistoricoAlteracoes` têm a coluna
  `TenantId` (FK Restrict). As partes owned (alergênicos do prato, pratos do cardápio, produção,
  caixa, avaliações, respostas) seguem o dono. `CategoriasFeedback` e `Alergenos` são globais.
- **O calendário é 1 para 1 com o restaurante**: é o conjunto das refeições
  (`CalendarioRefeicoes`) do tenant, sem tabela própria (ela só teria o `TenantId`).
- **Toda consulta filtra pelo tenant do usuário logado**: filtro global do EF
  (`HasQueryFilter`) nos repositórios e `"TenantId" = @tenantId` em todo SQL das queries Dapper.
  O tenant da requisição é definido no `RegistrarAcessoCommand` (`TenantAtual`, scoped).
- Ao gravar, o `SaveEntitiesAsync` preenche o `TenantId` dos registros novos.
- Únicos **por tenant**: turno (`TenantId + Data + TurnoId`), matrícula e e-mail do estudante.
  Únicos **no sistema todo**: e-mail e `IdExterno` do usuário.

---

## 2. Entidades e regras

Os horários e datas "de hoje" usam o fuso do RU, **UTC-3** fixo (Pau dos Ferros/RN não tem
horário de verão). Ver `Commands/HoraLocal.cs`. A Lambda roda em UTC, então nunca use
`DateTime.Now` para isso.

### Calendário de refeições (`CalendarioRefeicao`, tabela `CalendarioRefeicoes`)
Uma **refeição**: um dia num turno (`almoco` ou `janta`), com horário de abertura e fechamento e
o **cardápio atribuído** (`CardapioId`). É a âncora de tudo: produção, caixa, consumos e
feedbacks pertencem a uma refeição. Cada dia tem **no máximo um almoço e uma janta**.
- **Atribuir** (`PUT /api/calendario/{data}/{turno}` com `{ cardapioId }`): o cardápio tem que
  ser do mesmo turno (400). Sem refeição nesse dia e turno, ela é **criada com o horário do
  restaurante** para o turno. Qualquer dia aceita cardápio, inclusive datas passadas.
- **Trocar** o cardápio: permitido até a refeição ter **consumo ou feedback** (409 depois disso:
  o que foi servido e avaliado não muda de cardápio).
- **Tirar** (`DELETE /api/calendario/{data}/{turno}`): remove a refeição do calendário. 409 se
  já tiver produção, caixa, consumo ou feedback.
- `PUT /api/calendario/{id}` ajusta data, turno, horário e observações de uma refeição (só pelo
  Swagger). O fechamento precisa ser **depois** da abertura.
- O GET traz, em cada refeição, o cardápio (`id`, `nome`, `itens`, `categoriaNutricional`),
  `cardapioTravado` (já tem consumo ou feedback) e `possuiMovimento` (não pode ser tirada).
- Refeições antigas, de antes dos cardápios, podem estar sem cardápio: não aceitam consumo,
  caixa nem feedback até receberem um.
- **Dia sem funcionamento** (ver abaixo): o dia/turno fechado não aceita cardápio (409).
- **Período** (`POST /api/calendario/periodo`, botão "Preencher período"): o mesmo cardápio em
  todos os dias de `inicio` a `fim` (até 120 dias) que caem nos `diasDaSemana` marcados
  (0 = domingo ... 6 = sábado; o front começa em segunda a sexta). Dias fechados ficam de fora;
  dias com outro cardápio só mudam com `substituir: true`, e os que já têm consumo ou feedback
  nunca mudam. Devolve `{ atribuidos, jaTinham, ignorados: [{ data, motivo, detalhe }] }`
  (`motivo`: `fechado`, `outro_cardapio` ou `com_movimento`).
- Tirar o cardápio do dia apaga junto as **reservas** da refeição (elas não contam como
  movimento). O GET traz `reservas` (quantas) e `reservada` (o estudante logado reservou).

### Cardápio (`Cardapio`, tabelas `Cardapios` e `CardapiosPratos`)
Criado à parte na tela **Cardápios** e reutilizado: o mesmo cardápio vai para quantos dias
quiser. É uma **lista de pratos** (tela Pratos), na ordem em que aparecem. **Não tem preço**
(os preços são do restaurante, por turno).

| Campo | Regra |
|---|---|
| Nome | obrigatório, até 100; **único por restaurante e turno**, sem diferenciar maiúsculas (409) |
| Turno | `almoco` ou `janta`; **não muda** depois de criado |
| Pratos (`pratoIds`) | de 1 a 20 pratos do restaurante, sem repetir o mesmo prato, mas **com quantos pratos do mesmo tipo quiser** (ex.: duas proteínas); a ordem enviada é a ordem do cardápio (o front ordena por tipo: proteína, proteína vegetariana, guarnição, salada, sobremesa, bebida, outros) |
| Categoria (`categoriaNutricional` na API) | obrigatória, até 60 (texto livre: "Tradicional", "Vegetariano"...); a tela chama só de "Categoria" |

- Editar vale para **todos os dias** em que o cardápio está. Consumos já registrados guardam o
  valor pago e não mudam.
- As leituras devolvem `pratos: [{ id, nome, tipo, alergenos: ["Glúten", ...] }]`.
- **Excluir** só se ele não estiver em nenhum dia do calendário (409 com quantos dias são).
- Sem cardápio atribuído, a refeição **não aceita consumo, fechamento de caixa nem feedback** (409).

### Prato (`Prato`, tabelas `Pratos` e `PratosAlergenos`)
Cadastrado uma vez na tela **Pratos** e usado em quantos cardápios quiser.

| Campo | Regra |
|---|---|
| Nome | obrigatório, até 100; **único por restaurante**, sem diferenciar maiúsculas (409) |
| Tipo | `proteina`, `proteina_vegetariana`, `guarnicao`, `salada`, `sobremesa`, `bebida` ou `outros` (Ids 6, 7, 2, 3, 4, 5 e 8). O antigo `principal` (Id 1) foi retirado e os pratos dele viraram `outros` (migration `TiposDePratoERegistroDiario`) |
| Descrição | opcional, até 300 |
| Alergênicos (`alergenoIds`) | Ids de `GET /api/alergenos` (lista vazia se não tiver) |

- Editar vale para todos os cardápios em que o prato está.
- **Excluir** só se ele não estiver em nenhum cardápio (409 com quantos são).

### Alergênico (`Alergeno`, tabela `Alergenos`)
Lista fixa e global, gravada pela migration (`HasData`): 1 Glúten, 2 Lactose, 3 Leite, 4 Ovo,
5 Soja, 6 Amendoim, 7 Castanhas, 8 Peixe, 9 Crustáceos. Sem tela para editar.

### Reserva (`Reserva`, tabela `Reservas`)
Intenção de refeição: o **estudante** avisa que vai comer numa refeição do calendário. A
contagem aparece para o funcionário no calendário (ajuda a decidir quanto produzir).
- `PUT /api/calendario/{id}/reserva` reserva; `DELETE` cancela. Os dois devolvem a refeição.
- Precisa: cadastro no RU com **vínculo ativo**, refeição **com cardápio** e **antes da abertura**
  do turno (dia futuro, ou hoje antes do horário de abertura, UTC-3). Depois disso, 409.
- **Uma por estudante em cada refeição** (índice único); reservar de novo não dá erro.
- Não é obrigatória para comer nem entra no consumo: é só o aviso.

### Dia sem funcionamento (`DiaSemFuncionamento`, tabela `DiasSemFuncionamento`)
Dia em que o restaurante não abre (feriado, recesso, greve...), inteiro (`turno` nulo) ou só
num turno, com o **motivo** (obrigatório, até 200). O calendário mostra "Fechado · motivo".
- Fechar é barrado (409) se o dia/turno já tem **cardápio no calendário** (tire antes) ou se já
  está fechado (o dia inteiro cobre os dois turnos).
- Com o dia fechado, **atribuir cardápio dá 409**. Reabrir = excluir o registro.

### Aviso (`Aviso`, tabela `Avisos`)
Comunicado do restaurante para os estudantes: título (até 100), mensagem (até 1000), autor
(o funcionário logado), data de publicação (UTC) e, opcional, **"aparece até"** (`expiraEm`,
último dia, não pode ser no passado).
- `GET /api/avisos` devolve só os **vigentes** (sem prazo ou com prazo hoje ou depois); o
  funcionário vê todos em `/api/avisos/todos`.
- O front mostra os vigentes no topo do Calendário e do Feedback; quem fecha um aviso não o vê
  mais naquele navegador. Mudanças avisam pelo WebSocket (`avisos-atualizados`).

### Produção (`Producao`, tabela `Producoes`, 1 para 1 com o turno)
Registrada na tela **Registro diário** do funcionário (`PUT /api/calendario/{id}/producao`), que
também fecha o caixa do turno.

| Campo | Regra |
|---|---|
| `quantidadeProduzida` | obrigatória: refeições produzidas, inteiro ≥ 0 |
| `quilosProduzidos` | opcional: quilos de comida feitos, 0 a 10.000, 2 casas |
| `quilosSobra` | opcional: quilos que sobraram, 0 a 10.000, 2 casas; **não passa** dos produzidos |
| `pessoasAtendidas` | opcional: pessoas que comeram, contadas pela equipe, inteiro ≥ 0 |
| `observacoes` | opcional, até 500 |

- **O servido do dashboard** é a contagem dos registros de consumo do turno; **sem nenhum
  consumo registrado**, vale `pessoasAtendidas` (o ponto de venda ainda não tem tela).
- Excedente = produzido − servido (nunca negativo), calculado na leitura.

### Fechamento de caixa (`FechamentoCaixa`, tabela `FechamentosCaixa`, 1 para 1 com o turno)
"Pagamentos/Caixa" da especificação: valor **contado em dinheiro** e valor **recebido via Pix**
(≥ 0) informados pelo funcionário ao fechar o turno.
- Exige cardápio atribuído.
- Real arrecadado = dinheiro + Pix.
- Pode ser corrigido (o PUT substitui os valores).

### Estudante (`Estudante`, tabela `Estudantes`)
Nome, e-mail institucional (domínio `ufersa.edu.br` ou subdomínio, como `alunos.ufersa.edu.br`,
o mesmo do login com Google; gravado em minúsculas), matrícula, curso, vínculo e tipo de
subsídio.
- **O próprio aluno cria o cadastro** ao informar matrícula e curso ao concluir o cadastro
  (primeiro acesso) ou em "Meu perfil" (`PUT /profile`): começa ativo, com subsídio `padrao`, e já fica ligado ao usuário. Se já
  existir cadastro com o e-mail dele (feito pelo funcionário), matrícula, curso e nome são
  atualizados.
- Enquanto não informar, o front leva o aluno ao perfil depois do login, mostra um aviso no
  topo (e um ponto laranja na foto) e não deixa enviar feedback; a API responde 409 no feedback
  e na reserva.
- **Matrícula e e-mail são únicos** (409).
- **Matrícula com pelo menos 10 dígitos** (letras, ponto e hífen não contam; até 20 caracteres no
  total), ao criar ou alterar o cadastro (perfil, conclusão do cadastro, troca para estudante e
  `POST /api/estudantes`). Cadastros antigos mais curtos continuam até serem alterados.
- **QR Code de pagamento** ("Meu QR Code", `PUT /api/qrcode`, multipart, campo `imagem`): a foto
  do QR Code com que o aluno paga, JPG, PNG ou WebP até 2 MB, no bucket das fotos de perfil em
  `estudantes/{id}` (coluna `Estudantes.QrCodeChave`). `GET` devolve `{ imagemUrl }` (link de 1
  hora ou nulo) e `DELETE` remove. Só o próprio aluno vê.
- Começa com vínculo **ativo**. Vínculo `inativo` (formatura, trancamento...) não consome como
  estudante nem envia feedback.
- Tipo de subsídio: `padrao` paga o preço do aluno; `isento` não paga (por exemplo, auxílio
  alimentação).
- Nome e e-mail ficam no estudante porque o cadastro pode acontecer antes do primeiro login
  dele (feito pelo funcionário).

### Registro de consumo (`RegistroConsumo`, tabela `RegistrosConsumo`)
Uma refeição servida no ponto de venda. É a base dos indicadores.
- **Estudante** (aluno): precisa existir e estar ativo. É identificado por `qrcode` (simulado)
  ou `matricula` (padrão). Paga o **preço do aluno** no turno, ou **R$ 0** se for isento; nesse
  caso não há forma de pagamento.
- **Externo** (visitante): sem cadastro, identificação sempre `balcao`, paga o **preço do
  visitante** no turno. A forma de pagamento é obrigatória.
- **O valor pago nunca vem do cliente**: sai dos **preços do restaurante** para o turno
  (almoço/janta) conforme o tipo. Sem cardápio atribuído ou sem o preço configurado: 409.
- Forma de pagamento: `dinheiro` ou `pix`, obrigatória quando há valor a pagar.
- O **horário precisa estar dentro do funcionamento do turno** (409). Se não for informado, vale o
  horário atual (UTC-3).
- A data é a do turno; o registro guarda só o horário.
- Cancelar (DELETE) apaga o registro (lançamento feito por engano).

### Feedback e avaliações (`Feedback`, tabelas `Feedbacks` e `Avaliacoes`)
O **estudante logado** com vínculo ativo manda feedback de dois jeitos. **Geral sobre o RU**
(`calendarioRefeicaoId` nulo): só o assunto e o comentário, **sem notas** (mandar notas dá 400),
quantos quiser; não entra nas médias do dashboard. Ou **avalia uma refeição servida** (`calendarioRefeicaoId`:
um dia + turno do calendário e, por ela, o cardápio): um assunto (categoria de feedback), um
comentário (até 2000 caracteres) e uma **nota de 1 a 5 para cada critério do assunto**
(`CategoriaAvaliacao.DoAssunto`; `GET /api/categorias-feedback` devolve os `criterios` de cada um):

| Assunto | Critérios avaliados |
|---|---|
| 1 Cardápio | qualidade, sabor, temperatura, variedade |
| 2 Filas e espera | tempo de espera (`tempo_espera`), organização, atendimento |
| 3 Atendimento | atendimento, tempo de espera, organização |
| 4 Higiene | limpeza, estrutura |
| 5 Estrutura | estrutura, limpeza, organização |
| 6 Preço | custo-benefício (`custo_beneficio`), qualidade, variedade |

Assunto sem mapa próprio pede os 7 critérios antigos (qualidade, sabor, temperatura, variedade,
atendimento, limpeza e estrutura). Os critérios ficam gravados pelo Id em `Avaliacoes.CategoriaId`
(1 a 7 os antigos; 8 tempo de espera, 9 organização, 10 custo-benefício).
- A refeição precisa ter cardápio e **já ter sido servida**: dia anterior a hoje, ou hoje depois
  da abertura do turno (UTC-3). Antes disso, 409.
- **Um feedback por estudante em cada refeição** (índice único `EstudanteId +
  CalendarioRefeicaoId`; repetir dá 409).
- **Todas as notas do assunto são obrigatórias, e só elas** (faltar ou sobrar critério dá 400). O
  dashboard calcula a média de cada critério **sobre os feedbacks que o avaliaram** e só mostra os
  critérios avaliados no período; feedbacks de antes desta regra têm os 7 critérios antigos.
- A data do feedback é a do envio (UTC-3). O status começa em `novo`. As listas devolvem
  `refeicao: { id, data, turno, cardapio }` (nula no feedback geral e nos de antes dos cardápios) e `notas` vazio (`{}`) no geral.
- O funcionário muda o status: `novo` → `em_analise` → `resolvido` (qualquer ordem). Mudar o
  status gera o evento de domínio `StatusFeedbackAlteradoDomainEvent`.
- **Respostas** (`RespostaFeedback`, tabela `RespostasFeedback`, parte do agregado): o
  funcionário responde (`POST /api/feedbacks/{id}/respostas`, texto até 1000) e o estudante vê
  em "Meus feedbacks". Responder um feedback **`novo` o passa para `em_analise`**. As listas
  devolvem `respostas: [{ id, texto, criadaEm, autor }]`.
- O estudante vem do token, nunca do corpo da requisição.

### Categorias de feedback (`CategoriaFeedback`, tabela `CategoriasFeedback`)
Assuntos fixos, gravados pela migration (`HasData`): 1 Cardápio, 2 Filas e espera,
3 Atendimento, 4 Higiene, 5 Estrutura, 6 Preço. Os nomes precisam bater com o tipo
`CategoriaFeedback` do front (`dashboard.models.ts`). Não há tela nem rota para editá-las.

### Usuário (`Usuario`, tabela `Usuarios`)
Pertence a um tenant. Campos: `IdExterno` (o `sub` do Cognito, único), e-mail do login (único
no sistema, minúsculas), **nome completo** e **data de nascimento** (nulos até o cadastro ser
concluído), perfil, data de criação e `CadastroConcluidoEm` (UTC; nulo = cadastro incompleto).
- Funcionário: criado pelo cadastro, já completo.
- Estudante ou visitante federado: criado no primeiro login com Google, incompleto e com o
  perfil por escolher; conclui em `PUT /api/usuarios/me/cadastro` `{ nome, dataNascimento,
  perfil, matricula, curso }` (mesmas regras de nome e data do cadastro). `perfil`
  (`estudante` ou `visitante`) é obrigatório enquanto `PerfilEscolhidoEm` é nulo; para o
  estudante, matrícula e curso também (mesmas regras do perfil, 409 se a matrícula for de
  outro), criando ou atualizando o cadastro do RU na mesma gravação. O e-mail é sempre o do
  login.
- `GET /api/usuarios/me` devolve `perfilEscolhido` (falso até a escolha) e `cadastroCompleto`
  só é verdadeiro com o perfil escolhido.
- **Trocar depois** (`PUT /api/usuarios/me/perfil` `{ perfil, matricula?, curso? }`, card "Tipo de
  conta" em "Meu perfil"): quem entrou pelo Google passa de estudante para visitante federado e
  volta quando quiser. Ao virar visitante o cadastro do RU **fica guardado** (o visitante não
  reserva nem avalia). Para virar estudante, com cadastro do RU para o e-mail os dados são
  reaproveitados (matrícula e curso, se vierem, corrigem); sem cadastro, matrícula e curso são
  obrigatórios e criam um (409 se a matrícula for de outro).
- Contas anteriores a esta regra ficaram com o cadastro incompleto e passam pela mesma tela.

### Perfil do usuário (`GET/PUT /profile`, DynamoDB + S3)
Tela "Meu perfil" no front (`/perfil`), para funcionário, estudante e visitante federado.
- `PUT /profile` (multipart/form-data): nome completo e data de nascimento (mesmas regras do
  cadastro) e, opcional, a **foto** (JPG, PNG ou WebP, até 2 MB).
- **Estudante**: também `matricula` (obrigatória, até 20, só letras, números, ponto e hífen, com
  pelo menos 10 dígitos;
  **única**, 409 se for de outro aluno) e `curso` (obrigatório, até 100). Criam ou atualizam o
  cadastro do RU (ver Estudante). O funcionário não manda esses campos.
- `GET /profile` e `GET /api/usuarios/me` devolvem `matricula` e `curso` (nulos para o
  funcionário e para o aluno que ainda não informou).
- A foto vai para o bucket **privado** do S3 (`Perfil:Bucket`), em `perfis/{sub}/foto-{data}.{ext}`;
  a anterior é apagada depois que a nova é gravada. A tela recebe um link temporário (1 hora).
- O perfil vai para a tabela do DynamoDB `Perfil:Tabela` (`pedroqueiroz-message-2026.2`), um
  item por usuário: `id` (sub do Cognito, chave de partição), `tenantId`, `email`, `nome`,
  `dataNascimento`, `perfil`, `fotoChave`, `atualizadoEm`.
- Nome e data de nascimento também são gravados no `Usuario` (Postgres), para o app mostrar o
  mesmo nome em todo lugar. Se a gravação falhar, a foto nova é apagada do bucket.
- `GET /profile` lê o item do DynamoDB; quem ainda não salvou o perfil vê os dados do cadastro,
  sem foto.

### Assistente do funcionário (`POST /api/chat`, Gemini)
Chat flutuante do funcionário (o estudante não vê o botão e recebe 403 na rota). Responde
perguntas sobre os dados do restaurante ("qual foi o cardápio de ontem?", "quantas refeições
servimos esta semana?").
- **Cada funcionário tem uma conversa**, guardada no DynamoDB (tabela `Chat:Tabela`, padrão
  `pedroqueiroz-cumbuca-chat`): um item por mensagem, chave `usuario` (o `sub` do Cognito) +
  `sk` (data e hora UTC), com `papel`, `texto`, `consultas`, `criadaEm`, `tenantId` e
  `expiraEm`.
- **Mensagens com mais de 30 dias são apagadas** (`Chat:DiasRetencao`): cada uma nasce com
  `expiraEm` = criação + 30 dias e o **TTL** da tabela apaga sozinho. A leitura também ignora as
  vencidas (o TTL pode levar até uns dois dias para apagar).
- `GET /api/chat`: as últimas 100 mensagens dos últimos 30 dias (`{ mensagens, diasRetencao,
  guardada }`). `POST /api/chat` `{ pergunta }` (até 2000 caracteres): a API manda ao Gemini as
  **últimas 20 mensagens** como contexto + a pergunta, e grava a pergunta e a resposta. Se o
  Gemini falhar, nada é gravado. `DELETE /api/chat`: o funcionário apaga a própria conversa.
- Sem a tabela configurada, o chat funciona sem guardar (`guardada: false`); se o DynamoDB
  falhar ao gravar, a resposta chega do mesmo jeito com `guardada: false`.
- **Pelo WebSocket**: com a conexão aberta, o front manda `{"action":"chat","id","pergunta",
  "token"}` (o ID token no corpo, nunca na URL). A Lambda do WebSocket responde `chat-digitando`
  na hora, chama `POST /api/chat` com o token (as mesmas regras e permissões) e devolve
  `chat-resposta` ou `chat-erro` **só para aquela conexão**. Sem conexão, o front usa o
  `POST /api/chat` direto.
- A API chama o **Gemini** (`Gemini:Modelo`, padrão `gemini-3.5-flash-lite`, com `Gemini:NivelRaciocinio` = `low` para responder
  rápido) com *function calling*.
  As ferramentas são **só de leitura** e usam as queries da API, então ficam no **tenant do
  funcionário**: calendário (cardápio, pratos, alergênicos, reservas, produção, caixa),
  indicadores (produzido, servido, excedente, estudantes x externos, arrecadação), feedbacks
  (resumo, médias e os 40 mais recentes, **sem identificar o estudante**), cardápios, pratos,
  dias sem funcionamento, avisos e dados do restaurante (horários e preços).
- Responde `{ resposta, consultas, criadaEm, guardada }` (markdown simples e as ferramentas
  usadas, que o front mostra como "Consultou: ...").
- Limites: até 5 rodadas de consultas e **25 s** no total (a HTTP API corta em 30 s). Período
  máximo por consulta: 62 dias no calendário, 186 nos indicadores.
- Sem `Gemini:ApiKey` configurada, a rota responde **503** "assistente não configurado"; falha,
  limite de uso (429) ou demora do Gemini também viram 503 com a mensagem para o usuário.
- Logs (EventId 6xxx em [`LOGS.md`](LOGS.md)): duração, consultas feitas e tokens usados, **sem
  o texto** das perguntas e respostas.

### Auditoria (`HistoricoAlteracao`, tabela `HistoricoAlteracoes`)
**Toda gravação feita pelo `SaveEntitiesAsync`** gera uma linha por registro afetado: tabela,
ação (`criacao`, `edicao`, `exclusao`), usuário logado (ou nulo), data/hora em UTC e os valores
antes e depois em JSON (`jsonb`). É gravada na **mesma transação** dos dados. Só leitura, em
`GET /api/auditoria`.

---

## 3. Indicadores do dashboard

`GET /api/dashboard` devolve dados brutos: uma linha por turno que **já teve movimento**
(produção, consumo ou caixa) e os feedbacks. Os KPIs, gráficos e filtros são calculados no
front (`cumbuca-web/src/app/pages/dashboard/dashboard.utils.ts`).

| Campo | Regra |
|---|---|
| `produzido` | Produção do turno (0 enquanto não registrada) |
| `servido` | quantidade de consumos do turno; sem consumo, as pessoas que comeram informadas no registro diário |
| `excedente` | produzido − servido, mínimo 0 |
| `estudantes` / `externos` | consumos por tipo de cliente |
| `estimado` | soma do valor pago dos consumos (clientes × preço do restaurante no turno) |
| `dinheiro` / `pix` | valores do **fechamento de caixa**; com o caixa ainda aberto, a soma dos consumos pagos em cada forma |
| `real` | dinheiro + pix |
| `fluxoPorHora` | consumos na 1ª, 2ª e 3ª hora contadas da abertura do turno (o que passar entra na 3ª) |

Regras do front:
- **Alerta de excesso**: excedente acima de **10%** do produzido no turno.
- **Alerta de arrecadação**: arrecadado mais de **2%** abaixo do estimado.
- **Nota baixa**: média de um critério abaixo de **3,5** (só os avaliados no período).
- **Estimativa de produção** para uma data: média servida nas **últimas 4 ocorrências do mesmo dia
  da semana** e turno, mais **5%** de margem, arredondada para cima de 5 em 5.
- Período sem turnos com movimento: aviso "Não existem dados para o período selecionado".
- O dashboard **recarrega sozinho** quando a API avisa pelo WebSocket (`dashboard-atualizado`),
  depois de qualquer command que muda dados.

---

## 4. Arquitetura e padrão de código (API)

```
src/CumbucaSaas.Domain/Aggregates/XxxAggregate/   entidades, Enumerations, IXxxRepository
src/CumbucaSaas.Infrastructure/EntityConfigurations/   mapeamento EF (um por agregado)
src/CumbucaSaas.Infrastructure/Repositories/      repositórios (+ registro em DependencyInjection.cs)
src/CumbucaSaas.Infrastructure/CumbucaDbContext.cs DbSet + ApplyConfiguration explícito + auditoria
src/CumbucaSaas.API/Commands/XxxCommand.cs        record Command + Validator + Handler (MediatR + FluentResults)
src/CumbucaSaas.API/Queries/XxxQueries.cs          leitura com Dapper + view models
src/CumbucaSaas.API/Controllers/XxxController.cs   Result -> HTTP via this.ParaResposta(...)
src/CumbucaSaas.API/Program.cs                    registro de validators, queries, auth
```

- **Escrita** pelo domínio (EF Core + `SaveEntitiesAsync`); **leitura** direta com Dapper (SQL com
  nomes entre aspas, ex.: `"CalendarioRefeicoes"`).
- **Enumerations** (`Turno`, `StatusFeedback`, `TipoCliente`...) são gravadas pelo **Id**
  (colunas `XxxId`) e trafegam na API pelo **Name** (`"almoco"`, `"em_analise"`...).
- Agregados se referenciam **só por Id**, com chave estrangeira `Restrict` (sem navegação).
  Partes 1 para 1 de um agregado (produção, caixa) são `OwnsOne` com tabela própria.
- Erros: `NaoEncontradoError` (404), `ConflitoError` (409), `ValidacaoError` (400).
  `DomainException` é a guarda do domínio; quando a regra depende do estado, o handler a converte
  em `ConflitoError`. A que escapar vira **400** com a mensagem (no `RegistroRequisicoesMiddleware`);
  qualquer outra exceção vira **500** com o `correlationId` no corpo. Logs: [`LOGS.md`](LOGS.md).
- Commands que mudam dados chamam `INotificadorTempoReal.NotificarAsync("dashboard-atualizado")`
  **depois** de gravar.
- Datas em parâmetros Dapper vão como texto ISO com `CAST(@x AS date)`; `date` volta como
  `DateTime` e `time` como `TimeSpan`.
- Cada validator novo precisa de uma linha `AddScoped<IValidator<...>>` no `Program.cs`.

### Migrations (Visual Studio, Package Manager Console)

```powershell
Add-Migration NomeDaMudanca -Project CumbucaSaas.Infrastructure -StartupProject CumbucaSaas.API -OutputDir Migrations
Update-Database -Project CumbucaSaas.Infrastructure -StartupProject CumbucaSaas.API
```

Há **um só banco** (RDS PostgreSQL `cumbuca-db`) para local e AWS: revise a migration antes do
`Update-Database`. Nunca edite uma migration já aplicada; crie outra. A connection string local
fica nos **User Secrets** (`ConnectionStrings:CumbucaDb`), e na Lambda em
`ConnectionStrings__CumbucaDb`. **Nunca em arquivo versionado** (inclusive o
`launchSettings.json`).

---

## 5. Pendências conhecidas

- **Telas de cadastro no front**: ponto de venda (consumo). Hoje só pelo Swagger (produção e
  caixa já têm o Registro diário).
- **Quilos no dashboard**: quilos produzidos e de sobra são gravados, mas ainda não viram
  indicador (o excedente segue em refeições). O aluno se cadastra sozinho no perfil; o funcionário ainda não muda vínculo nem
  subsídio pela tela (só `PATCH /api/estudantes/{id}/vinculo` no Swagger).
- **Reservas no dashboard**: usar a contagem de reservas na estimativa de produção (hoje ela só
  aparece no calendário).
- **Relatórios CSV/PDF** com filtro por período (previstos na especificação, com S3).
- **Deploy da versão atual na Lambda**: gerar o pacote de novo (`aws/DEPLOY.md`, passo 4). A
  LabRole precisa poder chamar `cognito-idp:AdminCreateUser`, `AdminSetUserPassword` e
  `AdminDeleteUser` (cadastro de funcionário).
- **Confirmação de e-mail** no cadastro de funcionário (hoje a conta nasce verificada) e
  restrição de quem pode criar conta de funcionário (hoje qualquer pessoa cria).
- **Divisão entre tenants**: escolher/criar o tenant do usuário (hoje todos entram no tenant 1).
- **Indicadores por cardápio** no dashboard (média das notas e excedente de cada cardápio).
- Cadastro de estudante e ações sobre funcionários/alunos na Administração (hoje só consulta).
- Atribuir um cardápio a vários dias de uma vez (hoje é dia a dia na grade do calendário).
