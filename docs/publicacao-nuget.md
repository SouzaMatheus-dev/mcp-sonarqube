# Publicação NuGet

| Campo | Valor |
| --- | --- |
| **PackageId** | `SonarQube.McpServer` |
| **Tipo** | .NET Global Tool (`DotnetTool`) |
| **Comando CLI** | `sonarqube-mcp` |
| **Target** | `net8.0` |
| **Conta** | `matneves` |

## Consumir

```powershell
dotnet tool install --global SonarQube.McpServer
dotnet tool update --global SonarQube.McpServer
```

## Primeira publicação

O pacote ainda não existe. Antes da tag `v0.1.0`, cadastre o Trusted Publishing em [nuget.org](https://www.nuget.org/account/publishers):

| Campo | Valor |
| --- | --- |
| Proprietário do GitHub | `SouzaMatheus-dev` |
| Repositório | `mcp-sonarqube` |
| Arquivo do workflow | `.github/workflows/publish.yml` |
| Usuário NuGet | `matneves` |

Depois atualize `<Version>` em `src/SonarQube.McpServer/SonarQube.McpServer.csproj` e envie a tag:

```powershell
git tag v0.1.0
git push origin v0.1.0
```

O workflow testa, empacota e publica. A release no GitHub sai na mesma execução.

Para gerar o pacote local sem enviar:

```powershell
./scripts/publish-nuget.ps1
```
