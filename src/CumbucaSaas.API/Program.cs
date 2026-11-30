using System.Security.Claims;
using Amazon;
using Amazon.CognitoIdentityProvider;
using Amazon.DynamoDBv2;
using Amazon.S3;
using Amazon.Lambda.AspNetCoreServer.Hosting;
using CumbucaSaas.API.Assistente;
using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.API.Queries;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

const string CorsFront = "front";

var builder = WebApplication.CreateBuilder(args);

// Logs: texto de uma linha no Visual Studio, JSON por linha na Lambda (CloudWatch). Níveis no
// appsettings; eventos, campos e consultas prontas em docs/LOGS.md.
builder.ConfigurarLogs();

// Connection string do RDS em dev (Manage User Secrets). Registro explícito porque,
// quando o EF executa a API (Add-Migration / Update-Database), o carregamento
// automático dos User Secrets não acontece e a API cairia no localhost.
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
}

// No Lambda, as requisições da HTTP API (API Gateway) viram requisições do ASP.NET.
// Fora do Lambda (Visual Studio, local) esta linha não faz nada.
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(swagger =>
{
    // Botão "Authorize" do Swagger: cole o id_token do Cognito para testar as rotas protegidas.
    var esquema = new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "ID token do Cognito (id_token), sem o prefixo Bearer.",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    swagger.AddSecurityDefinition("Bearer", esquema);
    swagger.AddSecurityRequirement(new OpenApiSecurityRequirement { [esquema] = [] });
});

// Autenticação: o front manda o ID token do Cognito (Google institucional ou e-mail e
// senha). A API valida emissor e audiência e, a cada requisição, registra o acesso,
// define o tenant e acrescenta o perfil: Google é estudante, e-mail e senha é funcionário.
var autenticacao = builder.Configuration.GetSection(AutenticacaoOptions.Secao);
builder.Services.Configure<AutenticacaoOptions>(autenticacao);
var opcoesAutenticacao = autenticacao.Get<AutenticacaoOptions>() ?? new AutenticacaoOptions();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = opcoesAutenticacao.Authority;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = opcoesAutenticacao.Authority,
            // Só o ID token tem "aud" = client id (o access token do Cognito não tem).
            ValidAudience = opcoesAutenticacao.ClientId,
            NameClaimType = "email",
            RoleClaimType = ClaimTypes.Role
        };

        // Token recusado ou vencido e 403 vão para o log com o motivo.
        options.Events = ObservabilidadeExtensions.EventosJwt();
    });

builder.Services.AddAuthorization(options =>
{
    // Sem cadastro concluído (perfil escolhido, nome completo e data de nascimento), nenhuma rota de dados
    // responde: só as de /api/usuarios/me, que usam as policies Logado e ComPerfil.
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireRole(Perfis.Funcionario, Perfis.Estudante, Perfis.Visitante)
        .RequireClaim(Perfis.ClaimCadastroCompleto, "true")
        .Build();
    options.AddPolicy(Perfis.Funcionario, policy => policy
        .RequireRole(Perfis.Funcionario)
        .RequireClaim(Perfis.ClaimCadastroCompleto, "true"));
    options.AddPolicy(Perfis.Estudante, policy => policy
        .RequireRole(Perfis.Estudante)
        .RequireClaim(Perfis.ClaimCadastroCompleto, "true"));
    options.AddPolicy(Perfis.ComPerfil, policy => policy.RequireRole(Perfis.Funcionario, Perfis.Estudante, Perfis.Visitante));
    options.AddPolicy(Perfis.Logado, policy => policy.RequireAuthenticatedUser());
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IClaimsTransformation, UsuarioClaimsTransformation>();
builder.Services.AddScoped<IUsuarioAtual, UsuarioAtual>();

// Tenant da requisição: definido no RegistrarAcessoCommand, lido pelo EF e pelas queries.
builder.Services.AddScoped<TenantAtual>();
builder.Services.AddScoped<ITenantAtual>(sp => sp.GetRequiredService<TenantAtual>());

// Cadastro de funcionário: cria a conta de e-mail e senha no User Pool (credenciais da
// AWS pela cadeia padrão: LabRole na Lambda, arquivo de credenciais no Visual Studio).
builder.Services.AddSingleton<IAmazonCognitoIdentityProvider>(_ =>
    new AmazonCognitoIdentityProviderClient(RegionEndpoint.GetBySystemName(opcoesAutenticacao.Regiao)));
builder.Services.AddScoped<IProvedorIdentidade, CognitoProvedorIdentidade>();

// Perfil do usuário (GET/PUT /profile): dados no DynamoDB e foto num bucket privado do S3.
builder.Services.Configure<PerfilOptions>(builder.Configuration.GetSection(PerfilOptions.Secao));
var regiaoAws = RegionEndpoint.GetBySystemName(opcoesAutenticacao.Regiao);
builder.Services.AddSingleton<IAmazonDynamoDB>(_ => new AmazonDynamoDBClient(regiaoAws));
builder.Services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(regiaoAws));
builder.Services.AddScoped<IPerfisUsuario, DynamoPerfisUsuario>();
builder.Services.AddScoped<IFotosPerfil, S3FotosPerfil>();
builder.Services.AddScoped<IPerfilQueries, PerfilQueries>();

builder.Services.AddInfrastructure(builder.Configuration);

// Commands: MediatR com log (por fora, mede tudo e registra recusas) e validação no pipeline.
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssemblyContaining<Program>();
    cfg.AddOpenBehavior(typeof(LogBehavior<,>));
    cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
});
builder.Services.AddScoped<IValidator<AtualizarStatusFeedbackCommand>, AtualizarStatusFeedbackCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarCalendarioRefeicaoCommand>, AtualizarCalendarioRefeicaoCommandValidator>();
builder.Services.AddScoped<IValidator<CriarCardapioCommand>, CriarCardapioCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarCardapioCommand>, AtualizarCardapioCommandValidator>();
builder.Services.AddScoped<IValidator<RemoverCardapioCommand>, RemoverCardapioCommandValidator>();
builder.Services.AddScoped<IValidator<AtribuirCardapioCommand>, AtribuirCardapioCommandValidator>();
builder.Services.AddScoped<IValidator<AtribuirCardapioPeriodoCommand>, AtribuirCardapioPeriodoCommandValidator>();
builder.Services.AddScoped<IValidator<TirarCardapioCommand>, TirarCardapioCommandValidator>();
builder.Services.AddScoped<IValidator<CriarPratoCommand>, CriarPratoCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarPratoCommand>, AtualizarPratoCommandValidator>();
builder.Services.AddScoped<IValidator<RemoverPratoCommand>, RemoverPratoCommandValidator>();
builder.Services.AddScoped<IValidator<ReservarRefeicaoCommand>, ReservarRefeicaoCommandValidator>();
builder.Services.AddScoped<IValidator<CancelarReservaCommand>, CancelarReservaCommandValidator>();
builder.Services.AddScoped<IValidator<FecharDiaCommand>, FecharDiaCommandValidator>();
builder.Services.AddScoped<IValidator<ReabrirDiaCommand>, ReabrirDiaCommandValidator>();
builder.Services.AddScoped<IValidator<CriarAvisoCommand>, CriarAvisoCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarAvisoCommand>, AtualizarAvisoCommandValidator>();
builder.Services.AddScoped<IValidator<RemoverAvisoCommand>, RemoverAvisoCommandValidator>();
builder.Services.AddScoped<IValidator<ResponderFeedbackCommand>, ResponderFeedbackCommandValidator>();
builder.Services.AddScoped<IValidator<RegistrarProducaoCommand>, RegistrarProducaoCommandValidator>();
builder.Services.AddScoped<IValidator<FecharCaixaCommand>, FecharCaixaCommandValidator>();
builder.Services.AddScoped<IValidator<CadastrarEstudanteCommand>, CadastrarEstudanteCommandValidator>();
builder.Services.AddScoped<IValidator<AlterarVinculoEstudanteCommand>, AlterarVinculoEstudanteCommandValidator>();
builder.Services.AddScoped<IValidator<RegistrarConsumoCommand>, RegistrarConsumoCommandValidator>();
builder.Services.AddScoped<IValidator<CancelarConsumoCommand>, CancelarConsumoCommandValidator>();
builder.Services.AddScoped<IValidator<EnviarFeedbackCommand>, EnviarFeedbackCommandValidator>();
builder.Services.AddScoped<IValidator<CadastrarFuncionarioCommand>, CadastrarFuncionarioCommandValidator>();
builder.Services.AddScoped<IValidator<ConcluirCadastroCommand>, ConcluirCadastroCommandValidator>();
builder.Services.AddScoped<IValidator<TrocarPerfilCommand>, TrocarPerfilCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarPerfilCommand>, AtualizarPerfilCommandValidator>();
builder.Services.AddScoped<IValidator<AtualizarRestauranteCommand>, AtualizarRestauranteCommandValidator>();
builder.Services.AddScoped<IValidator<AlterarFotoRestauranteCommand>, AlterarFotoRestauranteCommandValidator>();
builder.Services.AddScoped<IValidator<AlterarQrCodeCommand>, AlterarQrCodeCommandValidator>();

// Queries: leitura direta (Dapper), sempre filtrada pelo tenant da requisição.
var connectionString = builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName)!;
builder.Services.AddScoped<IFeedbackQueries>(sp => new FeedbackQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<ICalendarioQueries>(sp => new CalendarioQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<ICardapioQueries>(sp => new CardapioQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IPratoQueries>(sp => new PratoQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IDiaSemFuncionamentoQueries>(sp => new DiaSemFuncionamentoQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IAvisoQueries>(sp => new AvisoQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IEstudanteQueries>(sp => new EstudanteQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IConsumoQueries>(sp => new ConsumoQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IDashboardQueries>(sp => new DashboardQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IAuditoriaQueries>(sp => new AuditoriaQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IUsuarioQueries>(sp => new UsuarioQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IFuncionarioQueries>(sp => new FuncionarioQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IAlunoQueries>(sp => new AlunoQueries(connectionString, sp.GetRequiredService<ITenantAtual>()));
builder.Services.AddScoped<IRestauranteQueries>(sp => new RestauranteQueries(
    connectionString, sp.GetRequiredService<ITenantAtual>(), sp.GetRequiredService<IFotosPerfil>()));

// Assistente do funcionário (chat flutuante): Gemini com consultas só de leitura aos dados
// do tenant. A chave fica nos User Secrets (Gemini:ApiKey) ou na Lambda (Gemini__ApiKey).
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.Secao));
builder.Services.AddHttpClient<GeminiCliente>(cliente =>
{
    cliente.BaseAddress = new Uri(GeminiCliente.UrlBase);
    cliente.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<FerramentasAssistente>();
builder.Services.AddScoped<AssistenteService>();
// Conversa de cada funcionário: tabela própria no DynamoDB, com TTL de Chat:DiasRetencao dias.
builder.Services.Configure<ChatOptions>(builder.Configuration.GetSection(ChatOptions.Secao));
builder.Services.AddScoped<IHistoricoChat, DynamoHistoricoChat>();

// Avisa o front, pela WebSocket API, quando algum command muda os dados.
builder.Services.Configure<TempoRealOptions>(builder.Configuration.GetSection(TempoRealOptions.Secao));
builder.Services.AddSingleton<INotificadorTempoReal, NotificadorWebSocket>();

// GET /api/saude: a API alcança o banco? (sem login)
builder.Services.AdicionarSaude();

var origens = builder.Configuration.GetSection("Cors:Origens").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy(CorsFront, policy => policy.WithOrigins(origens).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// Primeiro do pipeline: id de correlação, uma linha de log por requisição e tratamento das
// exceções que escaparem (400 para regra de domínio, 500 com o id de correlação no corpo).
app.UseMiddleware<RegistroRequisicoesMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors(CorsFront);
app.UseAuthentication();
// Depois da autenticação: UsuarioId, Perfil e TenantId entram no escopo de todos os logs.
app.UseMiddleware<EscopoUsuarioMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks(ObservabilidadeExtensions.RotaSaude).AllowAnonymous();

app.RegistrarInicio();

app.Run();
