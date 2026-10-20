# Configuração MCP

O token é um **user token**. Senha de login não autentica a API usada aqui. Cole o valor só no arquivo local do cliente.

## Gemini CLI — ferramenta global

`~/.gemini/settings.json` ou `.gemini/settings.json` do projeto.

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

## Gemini CLI — SonarCloud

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

## Gemini CLI — `dotnet run`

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

## Certificado interno

```json
"env": {
  "SONARQUBE_HOST_URL": "https://sonar.example.com",
  "SONARQUBE_TOKEN": "seu_user_token",
  "SONARQUBE_SKIP_TLS_VERIFY": "true"
}
```

Deixe `SONARQUBE_SKIP_TLS_VERIFY` desligado quando o certificado for válido.

Arquivos de exemplo em [`docs/examples/`](examples/).
