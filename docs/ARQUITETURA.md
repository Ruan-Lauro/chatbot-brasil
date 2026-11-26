# Arquitetura — "Vale a pena?"

> Como o sistema está construído hoje (fim da Fase 1) e para onde vai. O roteiro de fases,
> os dados e as regras de análise estão em [FASES.md](FASES.md); o histórico de decisões
> está em [DECISOES.md](DECISOES.md). Atualizado em 26/11/2026.

## Visão geral

API REST em **.NET 10 / ASP.NET Core** que busca dados públicos (RAIS via DataViva e
IBGE), guarda em cache no **PostgreSQL**, calcula indicadores e devolve um veredito.
A IA (Fase 2) entra por cima disso, usando os mesmos serviços.

```mermaid
flowchart TB
    U["Usuário<br/>Swagger · front · chat"] -->|HTTP JSON| C

    subgraph API["Chatbot.Api (ASP.NET Core)"]
        C["Controllers<br/>recebem HTTP e validam"] --> S["Services<br/>casos de uso"]
        S --> AV["Analise<br/>CalculadoraIndicadores<br/>AvaliadorCarreira"]
        S --> R["Data<br/>RepositorioReferencia"]
        S --> FC["Integrations/Cache<br/>decorators com cache"]
        FC --> CL["Integrations<br/>DataVivaClient · SidraClient<br/>IbgeLocalidadesClient"]
        FC --> CD["CacheDados<br/>memória + PostgreSQL"]
        AG["Agent (Fase 2)<br/>IA local ou nuvem"] -.-> S
    end

    R --> PG[("PostgreSQL<br/>municipio_ref · ocupacao_ref<br/>cache_consulta")]
    CD --> PG
    CL -->|HTTPS + retry/timeout| EXT["APIs públicas<br/>DataViva · IBGE/SIDRA"]

    classDef futuro stroke-dasharray: 5 5
    class AG futuro
```

**Regra de dependência:** as setas só apontam "para dentro". Controllers conhecem
Services; Services conhecem Models, interfaces de fontes e o repositório; **Models não
conhecem ninguém** (nem HTTP, nem banco). Por isso a regra de negócio é testada sem
internet e sem banco.

## Camadas e responsabilidades

| Pasta | Responsabilidade | Principais classes |
|---|---|---|
| `Controllers/` | Recebe HTTP, valida parâmetros, traduz o resultado em código HTTP | `MunicipiosController`, `OcupacoesController`, `ApiControllerBase` |
| `DTOs/` | Contratos da API: o formato exato do JSON que entra e sai | `BuscaQuery`, `EmpregoQuery`, `AnaliseCarreiraResponse`, `VereditoDto` |
| `Services/` | Casos de uso: juntam fontes, repositório e análise | `AnaliseCarreiraService`, `EmpregoOcupacaoService`, `PerfilMunicipioService`, `BuscaService` |
| `Services/Analise/` | A lógica de economista: fórmulas e regras do veredito | `CalculadoraIndicadores`, `AvaliadorCarreira`, `RegrasCarreira` |
| `Models/` | Domínio: objetos com regras próprias, sem dependências | `Municipio`, `Ocupacao`, `Localidade`, `SerieTemporal`, `Veredito`, `ResultadoFonte<T>` |
| `Integrations/` | Clientes das APIs externas, atrás de interfaces | `IFonteEmprego`, `IFonteDemografia`, `IFonteInflacao`, `DataVivaClient`, `SidraClient` |
| `Integrations/Cache/` | Cache na frente das fontes, sem que elas saibam | `CacheDados`, `FonteEmpregoComCache`, `CacheDeFonte` |
| `Data/` | EF Core: tabelas, migrations, busca por nome e carga inicial | `AppDbContext`, `RepositorioReferencia`, `InicializacaoBancoHostedService` |
| `Configuration/` | Configuração tipada lida do `appsettings.json` | `CacheOptions`, `FontesOptions` |

### DTO × Model × Entity

São três representações diferentes, cada uma com um motivo para mudar:

| | Exemplo | Muda quando… |
|---|---|---|
| **DTO** | `MunicipioDto(Codigo, Nome, Uf)` | o front precisar de outro formato de JSON |
| **Model** | `Municipio`, que valida os 7 dígitos e sabe gerar o código de 6 do DataViva | a regra de negócio mudar |
| **Entity** | `MunicipioRef`, uma linha da tabela `municipio_ref` | o banco mudar |

## Estrutura de pastas

```
chatbot/
├─ chatbot.slnx
├─ CLAUDE.md                       regras e comandos do projeto
├─ docker-compose.yml              PostgreSQL local (porta 5433)
├─ docs/                           ESTUDO · FASES · ARQUITETURA · DECISOES
├─ src/Chatbot.Api/
│  ├─ Program.cs                   injeção de dependência, cache, resiliência, Swagger
│  ├─ Controllers/
│  ├─ DTOs/Requests · DTOs/Responses
│  ├─ Models/                      (+ Enums/)
│  ├─ Services/                    (+ Analise/)
│  ├─ Integrations/                (+ DataViva/ · Sidra/ · Ibge/ · Cache/)
│  ├─ Data/                        (+ Entities/ · Migrations/)
│  └─ Configuration/
└─ tests/Chatbot.Tests/
   ├─ Models/ · DTOs/ · Integrations/ · Data/ · Services/ · Api/
   ├─ Apoio/                       HttpFalso, ApiDeTeste, BancoDeTeste, CacheFalso
   └─ Fixtures/                    respostas reais das APIs salvas em arquivo
```

## Fluxo de uma análise

`GET /api/v1/ocupacoes/3222/analise?municipio=3136702&anos=5`

```mermaid
sequenceDiagram
    autonumber
    participant U as Usuário
    participant C as OcupacoesController
    participant S as AnaliseCarreiraService
    participant R as RepositorioReferencia
    participant F as FonteEmpregoComCache
    participant D as DataVivaClient
    participant A as AvaliadorCarreira

    U->>C: GET /ocupacoes/3222/analise?municipio=3136702
    C->>C: valida (CBO 4 dígitos, município 7, anos 2–15)
    C->>S: ObterAsync("3222", query)
    S->>R: ocupação e município existem?
    R-->>S: Ocupacao 3222 · Juiz de Fora (MG)
    S->>F: série da ocupação na cidade
    alt está no cache e válida
        F-->>S: dados do cache (~ms)
    else não está ou venceu
        F->>D: GET raisEvolucao (nivel=municipio, loc=313670)
        D-->>F: série 2006–2025
        F->>F: grava no cache
        F-->>S: dados novos
    end
    Note over S,F: o mesmo para estado, Brasil, totais e IPCA (opcionais)
    S->>A: Avaliar(DadosCarreira)
    A-->>S: Veredito + indicadores + motivos + avisos
    S-->>C: ResultadoServico.Ok(AnaliseCarreiraResponse)
    C-->>U: 200 JSON
```

**Tradução dos resultados para HTTP:**

| Situação | Onde nasce | HTTP |
|---|---|---|
| Deu certo | `ResultadoServico.Ok` | **200** |
| Não há dados da ocupação na cidade | `dadosSuficientes: false` + `sugestao` | **200** (falta de dado não é erro) |
| Parâmetro inválido | validação do `[ApiController]` | **400** ProblemDetails |
| Município ou ocupação inexistente | `ResultadoServico.NaoEncontrado` | **404** ProblemDetails |
| Fonte fora do ar e sem cache | `ResultadoServico.Indisponivel` | **503** ProblemDetails |

## Padrões de projeto e conceitos de POO

| Padrão / conceito | Onde | Para quê |
|---|---|---|
| **Interface + injeção de dependência** | `IFonteEmprego`, `IFonteDemografia`, `IRepositorioReferencia` registradas no `Program.cs` | Trocar a implementação (fonte real, cache, falsa nos testes) sem mexer em quem usa |
| **Decorator** | `FonteEmpregoComCache` envolve `DataVivaClient` | Colocar cache sem alterar o cliente HTTP, que nem sabe que o cache existe |
| **Strategy** | `IAvaliador<TDados>` → `AvaliadorCarreira` (e `AvaliadorSetor` na Fase 4) | Regras de análise diferentes atrás do mesmo contrato |
| **Herança / classe base** | `ClienteHttpBase` → `DataVivaClient`, `SidraClient`, `IbgeLocalidadesClient` | Tratar rede, timeout e JSON inválido num lugar só |
| **Repository** | `RepositorioReferencia` | Isolar consultas do EF Core e a lógica de busca por nome |
| **Result object** | `ResultadoFonte<T>`, `ResultadoServico<T>` | Representar "sem dado" e "fonte fora" como valores, não como exceções |
| **Objeto de valor imutável** | `Municipio`, `Ocupacao`, `Localidade`, `Veredito` (`record`) | Validar na criação: não existe `Municipio` com código inválido |
| **Encapsulamento** | `SerieTemporal` ordena, recorta e calcula o próprio CAGR | A regra fica junto do dado |
| **Conversão implícita** | `Municipio` → `Localidade` | Mesma API de fonte para cidade, estado e Brasil |
| **Options pattern** | `CacheOptions`, `FontesOptions`, `RegrasCarreira` | Ajustar URLs, validade do cache e limites do veredito sem recompilar |

```mermaid
classDiagram
    direction LR
    class IFonteEmprego {
        <<interface>>
        ObterSerieOcupacaoAsync(cbo, local)
        ObterSerieTotalAsync(local)
    }
    class ClienteHttpBase {
        <<abstract>>
        #ConsultarAsync(url, converter)
    }
    class DataVivaClient
    class FonteEmpregoComCache {
        -IFonteEmprego interna
        -CacheDeFonte cache
    }
    class IAvaliador~TDados~ {
        <<interface>>
        Avaliar(dados) Avaliacao
    }
    class AvaliadorCarreira {
        -RegrasCarreira regras
    }
    class AnaliseCarreiraService

    ClienteHttpBase <|-- DataVivaClient
    IFonteEmprego <|.. DataVivaClient
    IFonteEmprego <|.. FonteEmpregoComCache
    FonteEmpregoComCache o-- IFonteEmprego : decora
    IAvaliador <|.. AvaliadorCarreira
    AnaliseCarreiraService --> IFonteEmprego
    AnaliseCarreiraService --> IAvaliador
```

## Banco de dados

```mermaid
erDiagram
    municipio_ref {
        varchar codigo_ibge PK "7 dígitos"
        varchar nome
        varchar uf
        varchar nome_normalizado "sem acento, indexado"
    }
    ocupacao_ref {
        varchar codigo_ocupacao PK "6 dígitos"
        varchar nome_ocupacao
        varchar nome_ocupacao_normalizado
        varchar cbo_familia "4 dígitos, indexado"
        varchar nome_familia
        varchar nome_familia_normalizado
    }
    cache_consulta {
        varchar chave PK "ex.: rais:ocupacao:3222:municipio:3136702"
        varchar fonte
        jsonb payload "resposta já convertida"
        timestamptz criado_em
        timestamptz expira_em
    }
```

- `municipio_ref` (5.571 linhas) e `ocupacao_ref` (2.694 linhas) são carregadas
  automaticamente na primeira execução, pela `InicializacaoBancoHostedService`.
- `cache_consulta` guarda as séries em `jsonb`. Validade: RAIS 30 dias, população 90,
  IPCA 30.
- As migrations ficam em `Data/Migrations` e são aplicadas sozinhas em desenvolvimento.

### Cache em duas camadas

```mermaid
flowchart LR
    Q["Consulta"] --> M{"Memória<br/>(IMemoryCache)"}
    M -->|achou| OK["Resposta ~ms"]
    M -->|não achou| P{"PostgreSQL<br/>cache_consulta"}
    P -->|válido| OK
    P -->|vencido ou ausente| API["API externa"]
    API -->|ok| G["Grava na memória<br/>e no banco"] --> OK
    API -->|falhou| V{"Tem cache vencido?"}
    V -->|sim| OKV["Usa o cache vencido<br/>com a data real do dado"]
    V -->|não| E["Erro → 503"]
```

## API REST

Prefixo `/api/v1`, JSON em camelCase, erros em **ProblemDetails**.

| Método | Rota | O que faz | Fase |
|---|---|---|---|
| GET | `/municipios?busca=juiz de fora` | Nome → código IBGE | 0 ✅ |
| GET | `/municipios/{codigo}/perfil` | População e emprego formal da cidade | 0 ✅ |
| GET | `/ocupacoes?busca=tecnico enfermagem` | Nome → família CBO | 0 ✅ |
| GET | `/ocupacoes/{cbo}/emprego?municipio=&anos=` | Séries de emprego e salário | 0 ✅ |
| GET | `/ocupacoes/{cbo}/analise?municipio=&anos=` | **Veredito "vale a pena?"** | 1 ✅ |
| POST | `/chat` | Pergunta livre respondida pela IA | 2 ⏳ |
| GET | `/setores/{cnae}/analise?municipio=` | Análise de setor | 4 ⏳ |
| GET | `/empresas/{cnpj}/analise` | Análise do mercado de uma empresa | 4 ⏳ |
| GET | `/health` | Banco acessível? | 0 ✅ |

### Testar pelo Swagger

Com o banco e a API rodando (ver [Como rodar](#como-rodar)), abra
**http://localhost:5029/swagger**. O navegador abre nessa página sozinho quando a API é
iniciada pelo Visual Studio ou pelo `dotnet run`.

1. Abra `GET /api/v1/municipios`, clique em **Try it out**, digite `juiz de fora` e
   clique em **Execute**. A resposta traz o código `3136702`.
2. Faça o mesmo em `GET /api/v1/ocupacoes` com `tecnico enfermagem`. A resposta traz a
   família `3222`.
3. Em `GET /api/v1/ocupacoes/{cbo}/analise`, preencha `cbo = 3222`,
   `Municipio = 3136702` e execute para ver o veredito.

Os textos do Swagger vêm dos comentários `///` dos controllers. O contrato bruto fica em
`/openapi/v1.json`, e há uma interface alternativa em `/scalar`.

## Resiliência

- **Retry, timeout e circuit breaker** em cada cliente HTTP
  (`Microsoft.Extensions.Http.Resilience`): 20 s por tentativa, 60 s no total.
- **Falha de uma fonte opcional não derruba a análise:** o indicador fica `sem_dado` e a
  confiança cai.
- **Cache vencido como reserva** quando a fonte está fora do ar.
- **Carga inicial em segundo plano:** a API responde mesmo enquanto os catálogos carregam.

## Testes

TDD: o teste é escrito antes do código. São **161 testes**, que rodam em ~1 s, sem internet,
sem banco real e sem IA.

| Área | Testes | Como |
|---|---|---|
| Models | 46 | Regras puras: validação de códigos, CAGR com anos faltando, normalização de texto |
| DTOs | 12 | Validação das requisições (`DataAnnotations`) |
| Integrations | 34 | Clientes HTTP com respostas reais salvas (`HttpFalso` + `Fixtures/`) e cache |
| Data | 12 | Busca por nome com EF Core InMemory |
| Services | 39 | Calculadora, avaliador e casos de uso com fontes falsas (NSubstitute) |
| Api | 18 | API inteira em memória (`WebApplicationFactory`): rotas, status HTTP e JSON |

```powershell
dotnet test
```

## Arquitetura-alvo (Fase 2 em diante)

```mermaid
flowchart LR
    U["POST /api/v1/chat"] --> CH["ChatController"]
    CH --> AG["Agente<br/>fluxo fixo em 2 chamadas"]
    AG --> LM["IModeloLinguagem"]
    LM --> OL["OllamaModeloLinguagem<br/>qwen3.5:4b local · dev"]
    LM --> AN["AnthropicModeloLinguagem<br/>SDK oficial · demo pública"]
    AG --> SV["Services existentes<br/>BuscaService · AnaliseCarreiraService"]
    AG --> VL["Validação<br/>números do texto = indicadores"]
```

- O provedor de IA é escolhido em `Ia:Provedor` no `appsettings`, sem mudar código.
- A IA usa **exatamente os mesmos services** da API REST: o que é testado nos endpoints
  é o que o chat responde.
- Novas fontes (INEP, BrasilAPI, CAGED) entram como novas interfaces em
  `Integrations/`, com cache pelo mesmo decorator.

## Como rodar

Pré-requisitos: .NET 10 SDK e Docker Desktop.

```powershell
docker compose up -d
```

```powershell
dotnet run --project src/Chatbot.Api --launch-profile http
```

Depois, abra **http://localhost:5029/swagger**. Na primeira execução a API cria as
tabelas e carrega os municípios e as ocupações, o que leva alguns segundos.

## Tecnologias

| Item | Tecnologia |
|---|---|
| Linguagem / framework | C# 14, .NET 10, ASP.NET Core Web API |
| Banco | PostgreSQL 17 (Docker), EF Core 10 + Npgsql |
| HTTP resiliente | `Microsoft.Extensions.Http.Resilience` |
| Documentação da API | OpenAPI nativo do .NET + Swagger UI + Scalar |
| Testes | xUnit, NSubstitute, `WebApplicationFactory`, EF Core InMemory |
| IA (Fase 2) | Ollama (`qwen3.5:4b`) local; SDK oficial da Anthropic para a versão pública |
