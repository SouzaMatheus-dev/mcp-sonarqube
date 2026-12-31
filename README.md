# McpSonarQube

[![NuGet](https://img.shields.io/nuget/v/McpSonarQube?logo=nuget&logoColor=white&label=NuGet&color=004880)](https://www.nuget.org/packages/McpSonarQube)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![C#](https://img.shields.io/badge/C%23-12-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![MCP](https://img.shields.io/badge/MCP-1.4-111111)](https://modelcontextprotocol.io)
[![License](https://img.shields.io/github/license/SouzaMatheus-dev/mcp-sonarqube?color=blue)](LICENSE)

Servidor [MCP](https://modelcontextprotocol.io) somente leitura para [SonarQube Server](https://docs.sonarsource.com/sonarqube-server/) e [SonarCloud](https://sonarcloud.io). O agente orienta o desenvolvedor antes do merge: Quality Gate, métricas, issues, security hotspots, regra de correção, exclusões e branches.

Funciona no Gemini CLI, Claude Desktop, Cursor, Copilot e Windsurf. O foco da documentação é o Gemini CLI.

O token fica na máquina de quem usa. O pacote não guarda segredo, URL nem organização. As respostas saem em JSON compacto, sem indentação, para gastar menos tokens no histórico do agente.

Repositório: https://github.com/SouzaMatheus-dev/mcp-sonarqube

## Escopo

Leitura da API REST. O servidor não muda Quality Gate, não resolve issue e não grava exclusão.

| Edição | O que responde |
| --- | --- |
| SonarQube Community 9.x e 10.x | Quality Gate, métricas, issues, hotspots e settings |
| Developer, Enterprise e Data Center | O mesmo, mais branches e pull requests |
| SonarCloud | O mesmo, com `SONARQUBE_ORGANIZATION` |

## Requisitos

| Item | Detalhe |
| --- | --- |
| .NET | SDK 8 para desenvolver. A ferramenta instalada usa o runtime exigido pelo `dotnet tool` |
| Token | User token do SonarQube ou SonarCloud. Senha de usuário não autentica esta API |
| Rede | HTTP ou HTTPS até o host configurado |

Gere o token em **My Account → Security → Generate Tokens**. Cole o valor só no `env` do cliente MCP.

## Instalação

```powershell
dotnet tool install --global McpSonarQube
dotnet tool update --global McpSonarQube
```

O comando instalado é `sonarqube-mcp`.

## Gemini CLI

Arquivo global: `~/.gemini/settings.json`. No projeto, o mesmo bloco vai em `.gemini/settings.json`.

```json
{
  "mcpServers": {
    "sonarqube": {
      "command": "sonarqube-mcp",
      "timeout": 60000,
      "trust": true,
      "env": {
        "SONARQUBE_HOST_URL": "http://localhost:9000",
        "SONARQUBE_TOKEN": "seu_user_token"
      }
    }
  }
}
```

SonarCloud:

```json
{
  "mcpServers": {
    "sonarqube": {
      "command": "sonarqube-mcp",
      "timeout": 60000,
      "trust": true,
      "env": {
        "SONARQUBE_HOST_URL": "https://sonarcloud.io",
        "SONARQUBE_TOKEN": "seu_user_token",
        "SONARQUBE_ORGANIZATION": "sua-organizacao",
        "SONARQUBE_AUTH": "bearer"
      }
    }
  }
}
```

`trust: true` libera as ferramentas de leitura sem pedir confirmação a cada chamada. O token continua só nesse arquivo local.

Sem instalação global, a partir do código:

```json
{
  "mcpServers": {
    "sonarqube": {
      "command": "dotnet",
      "args": ["run", "--project", "/caminho/para/src/SonarQube.McpServer/SonarQube.McpServer.csproj"],
      "timeout": 120000,
      "trust": true,
      "env": {
        "SONARQUBE_HOST_URL": "http://localhost:9000",
        "SONARQUBE_TOKEN": "seu_user_token"
      }
    }
  }
}
```

## Claude Desktop

`claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "sonarqube": {
      "command": "dotnet",
      "args": ["run", "--project", "/path/to/src/SonarQube.McpServer/SonarQube.McpServer.csproj"],
      "env": {
        "SONARQUBE_HOST_URL": "https://sonar.example.com",
        "SONARQUBE_TOKEN": "seu_user_token"
      }
    }
  }
}
```

## Cursor

```json
{
  "mcpServers": {
    "sonarqube": {
      "command": "sonarqube-mcp",
      "env": {
        "SONARQUBE_HOST_URL": "http://localhost:9000",
        "SONARQUBE_TOKEN": "seu_user_token"
      }
    }
  }
}
```

## Docker

```bash
docker build -t sonarqube-mcp .
docker run -i --rm \
  -e SONARQUBE_HOST_URL=http://localhost:9000 \
  -e SONARQUBE_TOKEN=seu_user_token \
  sonarqube-mcp
```

O processo fala MCP por stdin e stdout. Logs vão para stderr. O token não é impresso.

## Configuração

Nada disso entra no repositório. Variável vazia cai no padrão.

| Variável | Padrão | Função |
| --- | --- | --- |
| `SONARQUBE_HOST_URL` ou `SONAR_HOST_URL` | `http://localhost:9000` | Host do SonarQube Server ou `https://sonarcloud.io` |
| `SONARQUBE_TOKEN` ou `SONAR_TOKEN` | vazio | User token. Nunca senha |
| `SONARQUBE_ORGANIZATION` ou `SONAR_ORGANIZATION` | vazio | Obrigatória no SonarCloud para buscar projetos |
| `SONARQUBE_AUTH` ou `SONAR_AUTH` | `basic` | `basic` (token como usuário, senha vazia) ou `bearer` |
| `SONARQUBE_SKIP_TLS_VERIFY` | `false` | Aceita certificado TLS não confiável. Use só em laboratório |

O modo `basic` é o da API do SonarQube: `Authorization: Basic base64(token + ":")`. Use `bearer` se o token do SonarCloud exigir esse esquema.

## Uso

1. `sonar_validar_conexao`.
2. Se a chave do projeto não estiver na conversa, `sonar_search_projects`.
3. `sonar_orientar_revisao` com `headRevision` no commit da ponta, e siga `proximosPassos` com o desenvolvedor.
4. Security hotspots: `sonar_search_hotspots` e `sonar_show_hotspot`.
5. Bugs, vulnerabilidades e code smells: `sonar_search_issues`, `sonar_show_issue` e `sonar_show_rule`.
6. `sonar_get_quality_gate`, `sonar_arquivos_do_gate`, `sonar_get_measures`, `sonar_check_exclusions` e `sonar_list_branches` quando o passo pedir o detalhe.

Passe `branch` ou `pullRequest`, nunca os dois. Em pull request, use `onNewCode` true. Veredito `Análise desatualizada` espera o scanner desta ponta. Para uma lista curta de issues, use `severities` `BLOCKER` e `CRITICAL`.

## Catálogo

| Ferramenta | Uso |
| --- | --- |
| `sonar_validar_conexao` | Host, versão e se o token autentica, sem devolver o segredo |
| `sonar_search_projects` | Acha a `projectKey` |
| `sonar_get_quality_gate` | `PASSED`, `FAILED` ou `WARN`, com condições fora do limite |
| `sonar_get_measures` | Cobertura, ratings, hotspots, dívida, duplicação, bugs, vulnerabilidades e code smells |
| `sonar_orientar_revisao` | Veredito e próximos passos. Confere análise, código novo, Quality Gate, arquivos, hotspots, issues e regras silenciadas |
| `sonar_status_analise` | Se o scanner desta ponta terminou, falhou ou ainda está rodando. `ATUAL` significa revisão desta ponta; análise com mais de 14 dias ganha aviso |
| `sonar_periodo_codigo_novo` | O que conta como código novo: diff do pull request, versão anterior, dias ou branch de referência |
| `sonar_arquivos_do_gate` | Arquivos que puxam cobertura para baixo ou duplicação para cima. Em cobertura, 100% só entra se não houver arquivo pior |
| `sonar_search_hotspots` | Security hotspots com probabilidade, categoria, arquivo, linha e regra. Padrão `TO_REVIEW` |
| `sonar_show_hotspot` | Risco, avaliação, correção e trecho de código de um hotspot |
| `sonar_search_issues` | Bugs, vulnerabilidades e code smells abertos, com autor e último comentário |
| `sonar_show_issue` | Trecho, autor, comentários e correção de uma issue |
| `sonar_show_rule` | Causa e correção da regra, para explicar a issue ao desenvolvedor |
| `sonar_check_exclusions` | Exclusões de cobertura, análise e duplicação, e regras silenciadas |
| `sonar_list_branches` | Branches e pull requests analisados. No Community a resposta explica a limitação da edição |

`PASSED` corresponde a `OK` na API. `FAILED` corresponde a `ERROR`.

Métricas padrão de `sonar_get_measures`: `new_coverage`, `coverage`, `new_reliability_rating`, `reliability_rating`, `new_security_rating`, `security_rating`, `new_security_hotspots_reviewed`, `security_hotspots_reviewed`, `security_review_rating`, `new_security_review_rating`, `security_hotspots`, `new_security_hotspots`, `new_bugs`, `bugs`, `new_vulnerabilities`, `vulnerabilities`, `new_code_smells`, `code_smells`, `new_maintainability_rating`, `sqale_rating`, `sqale_index`, `new_technical_debt`, `new_duplicated_lines_density`, `duplicated_lines_density`.

`sonar_search_issues` com o tipo `SECURITY_HOTSPOT` ainda lista hotspots `TO_REVIEW`, no formato de issue. A consulta completa, com probabilidade, categoria, risco e correção, é `sonar_search_hotspots` e `sonar_show_hotspot`.

## Desenvolvimento

```powershell
dotnet test SonarQube.McpServer.slnx
```

A publicação no NuGet dispara na tag `v*`. O workflow `.github/workflows/publish.yml` testa, empacota e envia com Trusted Publishing, na conta `matneves`. O passo a passo da primeira vez está em [docs/publicacao-nuget.md](docs/publicacao-nuget.md).

Publicação local em arquivo único, sem AOT. A descoberta das ferramentas usa reflexão, então Native AOT fica desligado.

```powershell
dotnet publish src/SonarQube.McpServer/SonarQube.McpServer.csproj -c Release -p:PublishSingleFile=true
```

## Solução de problemas

| Sintoma | O que fazer |
| --- | --- |
| `Token ausente` | Preencha `SONARQUBE_TOKEN` no `env` do cliente. Não commite o valor. |
| `401` e texto sobre user token | A senha da conta não vale. Gere um token em My Account → Security. |
| `403` | O token precisa de Browse no projeto. |
| `SONARQUBE_ORGANIZATION` | No SonarCloud a busca de projetos exige a organização. |
| `branch ou pullRequest, não os dois` | Refaça a chamada com um só. |
| Branches vazias com aviso de Developer | A edição Community não expõe `/api/project_branches/list`. Quality Gate e issues seguem disponíveis. |
| Hotspots não aparecem na busca de issues | Use `sonar_search_hotspots`. Security hotspot e vulnerabilidade são listas diferentes na API. |
| Veredito `Análise desatualizada` | O scanner ainda roda, falhou ou o commit analisado não é a ponta. Passe `headRevision` e espere a análise nova. |
| Timeout de 30 segundos | Confira rede, VPN e `SONARQUBE_HOST_URL`. |

## Licença

[MIT](LICENSE).
