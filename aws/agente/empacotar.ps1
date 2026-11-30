# Gera o cumbuca-agente.zip para a Lambda CumbucaAgente (Python 3.12, x86_64).
#
# Nada é instalado no seu Python: o script cria um venv em aws\agente\.venv, instala nele o
# "uv" (instalador de pacotes) e baixa as dependências já no formato do Linux da Lambda para a
# pasta "pacote" (uv pip install --target), junto com o código do agente. Tudo vai para o zip.
# (O pip comum, rodando no Windows, mistura dependências só do Windows, como o pywin32.)
#
# Na pasta aws\agente:
#
#   powershell -ExecutionPolicy Bypass -File .\empacotar.ps1
#
# Precisa de Python 3.10+ no PATH (só para criar o venv).

$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$venv = Join-Path $raiz '.venv'
$pythonVenv = Join-Path $venv 'Scripts\python.exe'
$pacote = Join-Path $raiz 'pacote'
$zip = Join-Path $raiz 'cumbuca-agente.zip'

if (-not (Test-Path $pythonVenv)) {
    Write-Host 'Criando o venv em .venv...'
    python -m venv $venv
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível criar o venv.' }
}

Write-Host 'Instalando o uv no venv...'
& $pythonVenv -m pip install --quiet --disable-pip-version-check uv
if ($LASTEXITCODE -ne 0) { throw 'Não foi possível instalar o uv no venv.' }

if (Test-Path $pacote) { Remove-Item $pacote -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

Write-Host 'Baixando as dependências para o Linux da Lambda (Python 3.12, x86_64)...'
& $pythonVenv -m uv pip install `
    --quiet `
    --target $pacote `
    --python-platform x86_64-manylinux_2_28 `
    --python-version 3.12 `
    --only-binary :all: `
    --requirement (Join-Path $raiz 'requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'O uv falhou ao baixar as dependências.' }

Copy-Item (Join-Path $raiz 'agente.py'), (Join-Path $raiz 'ferramentas.py'), (Join-Path $raiz 'memoria.py') $pacote

# O boto3 vai junto (o do runtime da Lambda é mais antigo do que o Strands espera).
Get-ChildItem $pacote -Recurse -Directory -Filter '__pycache__' | Remove-Item -Recurse -Force

Write-Host 'Compactando...'
Compress-Archive -Path (Join-Path $pacote '*') -DestinationPath $zip -Force

$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Pronto: $zip ($mb MB)."
if ($mb -gt 50) {
    Write-Host 'Mais de 50 MB: suba o zip num bucket do S3 e, na Lambda, use "Fazer upload de -> local do Amazon S3".'
}