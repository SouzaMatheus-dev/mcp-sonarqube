# Publicação NuGet

| Campo | Valor |
| --- | --- |
| **PackageId** | `McpSonarQube` |
| **Tipo** | .NET Global Tool (`DotnetTool`) |
| **Comando CLI** | `sonarqube-mcp` |
| **Target** | `net8.0` |
| **Conta** | `matneves` |

## Consumir

```powershell
dotnet tool install --global McpSonarQube
dotnet tool update --global McpSonarQube
```

## Primeira publicação

O pacote ainda não existe. Antes da tag `v0.1.0`, cadastre o Trusted Publishing em [nuget.org](https://www.nuget.org/account/publishers):

| Campo | Valor |
| --- | --- |
| Proprietário do GitHub | `SouzaMatheus-dev` |
| Repositório | `mcp-sonarqube` |
| Arquivo do workflow | `.github/workflows/publish.yml` |
| Usuário NuGet | `matneves` |

O `README.md` da raiz é a página que a comunidade lê no NuGet. No mesmo commit da versão, atualize o catálogo, o uso e a solução de problemas. O teste `ReadmeDoPacoteCitaCadaFerramenta` falha se uma ferramenta nova não estiver nesse arquivo. Atualize também `<Description>` quando o propósito visível do pacote mudar.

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
