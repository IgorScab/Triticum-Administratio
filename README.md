# Triticum Administratio v1.12

Aplicativo WPF para operação local no Windows 11 x64. A distribuição inclui o instalador, um executável autocontido, manual e avisos das dependências.

## Abrir

Execute Triticum-Administratio-v1.12-Setup.exe e abra Triticum pelo menu Iniciar. O banco nasce vazio em `%LOCALAPPDATA%\GestaoArtesanal\negocio.sqlite`. A publicação portátil usa o mesmo local por padrão. Para testes, abra `Triticum.exe --dados "C:\pasta\QA-isolada"`.

## Atualizar de Gestão Artesanal

Feche a versão anterior e execute o novo instalador com o mesmo usuário do Windows. O Triticum usa a mesma pasta de dados e o mesmo bloqueio local da versão 1.2. Bancos mais antigos recebem um backup antes da atualização para o esquema 7. A publicação portátil também abre o banco já existente. Os pacotes MSI e Burn mantêm os códigos de atualização da versão 1.0.0.

## Compilar no Windows

Instale o SDK .NET 10 x64. A compilação de referência utilizou o SDK 10.0.404 com runtime 10.0.15. Execute na raiz da solução com PowerShell.

```powershell
dotnet restore GestaoArtesanal.sln -r win-x64 --configfile NuGet.Config
dotnet build GestaoArtesanal.sln -c Release --no-restore
dotnet test Tests/Tests.csproj -c Release --no-restore
dotnet run --project Desktop/Desktop.csproj -c Release
```

Para gerar os exemplos de exportação durante o teste, indique uma pasta de QA vazia em `$env:GA_QA_EXPORTS`. As fixtures usam diretórios temporários. Para testar novamente a interface publicada, execute o script Verificar-Interface.ps1 em uma sessão interativa do Windows.

## Publicar e empacotar

Extraia as ferramentas WiX 3.14.1 para uma pasta local. Os fontes do instalador e os textos de licença acompanham o projeto.

```powershell
.\scripts\Empacotar.ps1 -WixBin "C:\Ferramentas\wix314" -Destino ".\dist"
.\scripts\Verificar-Interface.ps1 -Exe ".\dist\publicacao\Triticum.exe" -PastaQA ".\qa-interface-nova"
```

O resultado é um Setup.exe que contém um MSI por usuário. O atalho do menu Iniciar e o manual acompanham a instalação. O executável portátil fica em dist/publicacao. Para outra arquitetura, publique com o RID adequado, ajuste a plataforma do pacote e Win64 no instalador e valide o provedor SQLite, o WPF e o instalador no hardware de destino.

## Arquivos

- **Domain** mantém conversões, escalas e regras de apuração.
- **Data** mantém serviços, consultas SQLite, migrações, simulações e restauração.
- **Reports** gera PDF, CSV e XLSX.
- **Desktop** contém interface WPF, editor de fichas e operações, navegação e temas.
- **Tests** contém testes de domínio, integração real, migração e carga.
- **installer e scripts** contêm os fontes e rotinas de distribuição e validação da interface.
- **docs** contém o manual offline, as decisões técnicas e licenças.

Consulte o registro de validação entregue com a distribuição para distinguir os fluxos exercitados em serviço, interface e instalação.
