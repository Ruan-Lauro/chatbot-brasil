# Arquitetura — "Vale a pena?"

> Como o sistema está construído hoje (fim da Fase 2) e para onde vai. O roteiro de fases,
> os dados e as regras de análise estão em [FASES.md](FASES.md); o histórico de decisões
> está em [DECISOES.md](DECISOES.md). Atualizado em 26/11/2026.

## Visão geral

API REST em **.NET 10 / ASP.NET Core** que busca dados públicos (RAIS via DataViva e
IBGE), guarda em cache no **PostgreSQL**, calcula indicadores e devolve um veredito.
O agente de chat (Fase 2) entra por cima disso: a IA entende a pergunta e explica o
resultado, mas usa os mesmos serviços da API.

```mermaid
flowchart TB
    U["Usuário<br/>Swagger · front"] -->|HTTP JSON| C

    subgraph API["Chatbot.Api (ASP.NET Core)"]
        C["Controllers<br/>recebem HTTP e validam"] --> S["Services<br/>casos de uso"]
        C -->|POST /chat| AG["Agent<br/>AgenteChat · Extrator · Redator"]
        AG --> S
        AG --> LM["IModeloLinguagem<br/>Ollama ou Anthropic"]
        S --> AV["Analise<br/>CalculadoraIndicadores · TendenciaEmprego<br/>AvaliadorCarreira · AvaliadorSetor"]
        S --> R["Data<br/>RepositorioReferencia<br/>FonteEducacaoBanco"]
        S --> FC["Integrations/Cache<br/>decorators com cache"]
        FC --> CL["Integrations<br/>DataVivaClient · SidraClient<br/>BrasilApiClient · IbgeLocalidadesClient"]
        FC --> CD["CacheDados<br/>memória + PostgreSQL"]
    end

    LM -->|HTTP local · padrão| OL["Ollama<br/>qwen3.5:4b"]
    LM -.->|SDK oficial · Ia:Provedor=Anthropic| AN["API Anthropic<br/>claude-opus-5-5"]
    R --> PG[("PostgreSQL<br/>municipio_ref · ocupacao_ref · setor_ref<br/>cache_consulta<br/>formados_curso_uf · curso_publico")]
    INEP["Microdados INEP<br/>zip anual"] -->|comando importar-inep| PG
    CAGED["Microdados Novo CAGED<br/>.7z mensais"] -->|comando importar-caged| PG
    CD --> PG
    CL -->|HTTPS + retry/timeout| EXT["APIs públicas<br/>DataViva · IBGE/SIDRA · BrasilAPI"]
```

**Regra de dependência:** as setas só apontam "para dentro". Controllers conhecem
Services; Services conhecem Models, interfaces de fontes e o repositório; **Models não
conhecem ninguém** (nem HTTP, nem banco). Por isso a regra de negócio é testada sem
internet e sem banco.

## Camadas e responsabilidades

| Pasta | Responsabilidade | Principais classes |
|---|---|---|
| `Controllers/` | Recebe HTTP, valida parâmetros, traduz o resultado em código HTTP | `MunicipiosController`, `OcupacoesController`, `SetoresController`, `EmpresasController`, `ChatController`, `ApiControllerBase` |
| `Agent/` | O chat: IA entende a pergunta, código resolve e calcula, IA explica, código confere | `AgenteChat`, `ExtratorIntencao`, `RedatorResposta`, `ValidadorNumeros`, `IModeloLinguagem`, `OllamaModeloLinguagem`, `AnthropicModeloLinguagem` |
| `Agent/Prompts/` | Textos de instrução da IA, versionados e embutidos no executável | `extracao.md`, `redacao.md`, `redacao_negocio.md` |
| `DTOs/` | Contratos da API: o formato exato do JSON que entra e sai | `BuscaQuery`, `EmpregoQuery`, `AnaliseCarreiraResponse`, `VereditoDto` |
| `Services/` | Casos de uso: juntam fontes, repositório e análise | `AnaliseCarreiraService`, `AnaliseSetorService`, `AnaliseEmpresaService`, `ResolucaoArea`, `EmpregoOcupacaoService`, `PerfilMunicipioService`, `BuscaService` |
| `Services/Analise/` | A lógica de economista: fórmulas e regras do veredito | `CalculadoraIndicadores`, `TendenciaEmprego`, `AvaliadorCarreira`, `RegrasCarreira`, `AvaliadorSetor`, `RegrasSetor` |
| `Models/` | Domínio: objetos com regras próprias, sem dependências | `Municipio`, `Ocupacao`, `Setor`, `Empresa`, `Cnpj`, `Localidade`, `Geografia`, `SerieTemporal`, `Veredito`, `ResultadoFonte<T>`, `DadosFormacao`, `CursosDaOcupacao`, `NomesDeNegocio` |
| `Integrations/` | Clientes das APIs externas, atrás de interfaces | `IFonteEmprego`, `IFonteDemografia`, `IFonteInflacao`, `IFonteRenda`, `IFonteSetores`, `IFonteEmpresas`, `IFonteEducacao`, `DataVivaClient`, `SidraClient`, `BrasilApiClient` |
| `Integrations/Inep/` | Leitura dos microdados do Censo da Educação Superior (CSV Latin-1 dentro do zip) | `LeitorCensoSuperior` |
| `Integrations/Cache/` | Cache na frente das fontes, sem que elas saibam | `CacheDados`, `FonteEmpregoComCache`, `CacheDeFonte` |
| `Data/` | EF Core: tabelas, migrations, busca por nome, carga inicial e dados do INEP importados | `AppDbContext`, `RepositorioReferencia`, `FonteEducacaoBanco`, `InicializacaoBancoHostedService` |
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
│  ├─ Agent/                       (+ Prompts/)  agente de chat
│  ├─ Controllers/
│  ├─ DTOs/Requests · DTOs/Responses
│  ├─ Models/                      (+ Enums/)
│  ├─ Services/                    (+ Analise/)
│  ├─ Integrations/                (+ DataViva/ · Sidra/ · Ibge/ · Cache/)
│  ├─ Data/                        (+ Entities/ · Migrations/)
│  └─ Configuration/
└─ tests/Chatbot.Tests/
   ├─ Models/ · DTOs/ · Integrations/ · Data/ · Services/ · Agent/ · Api/
   ├─ Apoio/                       HttpFalso, ApiDeTeste, BancoDeTeste, CacheFalso, ModeloFalso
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
| **Strategy** | `IAvaliador<TDados>` → `AvaliadorCarreira` e `AvaliadorSetor` | Regras de análise diferentes atrás do mesmo contrato |
| **Composição / reuso** | `TendenciaEmprego` usada pelos dois avaliadores | A regra da tendência (CAGR, salto, comparação com o Brasil) existe num lugar só |
| **Strategy (provedor de IA)** | `IModeloLinguagem` → `OllamaModeloLinguagem` ou `AnthropicModeloLinguagem` | Trocar a IA local pela da nuvem só na configuração; nos testes entra uma IA falsa |
| **Fallback / degradação graciosa** | `RedatorResposta.TextoPadrao`, cache vencido, indicadores `sem_dado` | O sistema continua respondendo quando uma peça falha (IA, fonte de dados) |
| **Herança / classe base** | `ClienteHttpBase` → `DataVivaClient`, `SidraClient`, `BrasilApiClient`, `IbgeLocalidadesClient` | Tratar rede, timeout e JSON inválido num lugar só |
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
    setor_ref {
        varchar codigo_subclasse PK "7 dígitos (CNAE)"
        varchar nome_subclasse
        varchar nome_subclasse_normalizado
        varchar cnae_classe "5 dígitos, indexado"
        varchar nome_classe
        varchar nome_classe_normalizado
        varchar secao "G = comércio, C = indústria…"
    }
    cache_consulta {
        varchar chave PK "ex.: rais:ocupacao:3222:municipio:3136702"
        varchar fonte
        jsonb payload "resposta já convertida"
        timestamptz criado_em
        timestamptz expira_em
    }
    formados_curso_uf {
        int ano PK
        varchar uf PK "vazio = curso sem município"
        varchar cine PK "código do curso, ex.: 0913E01"
        varchar nome_curso
        int concluintes
        int ingressantes
        int matriculas
    }
    curso_publico {
        int id PK
        int ano
        varchar codigo_municipio "7 dígitos"
        varchar uf
        varchar cine
        varchar instituicao "ex.: Universidade Federal do Piauí (UFPI)"
        varchar nome_curso
        bool presencial
        int concluintes
        int vagas
    }
    caged_ocupacao {
        varchar arquivo PK "ex.: CAGEDMOV202609"
        int competencia PK "mês da movimentação, 202609"
        varchar municipio PK "6 dígitos; 999999 = sem município"
        varchar familia PK "família CBO, 4 dígitos (indexada com a competência)"
        varchar uf "2 dígitos"
        int admissoes
        int desligamentos
    }
    caged_setor {
        varchar arquivo PK
        int competencia PK
        varchar municipio PK
        varchar classe PK "classe CNAE, 5 dígitos"
        varchar uf
        int admissoes
        int desligamentos
    }
    uso_ia {
        date dia PK "horário de Brasília"
        varchar modelo PK "ex.: Anthropic/claude-haiku-5-5"
        int chamadas
        bigint tokens_entrada
        bigint tokens_saida
        numeric custo_usd "estimado pela tabela de preços"
    }
```

- `municipio_ref` (5.571 linhas), `ocupacao_ref` (2.694) e `setor_ref` (1.300 subclasses CNAE) são carregadas
  automaticamente na primeira execução, pela `InicializacaoBancoHostedService`.
- `cache_consulta` guarda as séries em `jsonb`. Validade: RAIS 30 dias, população e PIB 90,
  IPCA 30, CNPJ 7.
- `formados_curso_uf` (~6.300 linhas por ano) e `curso_publico` (~17.700) vêm do Censo da
  Educação Superior do INEP, importado por comando (veja "Como rodar"). Só guardam totais:
  o arquivo original tem 720 mil linhas e 453 MB.
- `caged_ocupacao` e `caged_setor` vêm do Novo CAGED, importado por comando. Cada arquivo
  mensal (CAGEDMOV, CAGEDFOR, CAGEDEXC) grava as suas linhas, e as consultas somam todas:
  assim reimportar um arquivo só troca as linhas dele, e as exclusões entram com sinal negativo.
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
| GET | `/ocupacoes/{cbo}/analise?municipio=` ou `?uf=` ou `?regiao=` (sem nenhum: Brasil) `&anos=` | **Veredito "vale a pena?"** na cidade, estado, região ou Brasil | 1 ✅ |
| POST | `/chat` | Pergunta livre respondida pela IA (limite de 30 por hora por IP) | 2 ✅ |
| GET | `/setores?busca=padaria` | Tipo de negócio → classe CNAE (aceita nomes populares) | 4 ✅ |
| GET | `/setores/{cnae}/analise?municipio=` ou `?uf=` ou `?regiao=` `&anos=` | **Veredito do mercado de um setor** | 4 ✅ |
| GET | `/empresas/{cnpj}/analise` | Mercado do setor de uma empresa, na cidade dela (sem sócios) | 4 ✅ |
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
4. Em `GET /api/v1/setores` busque `padaria` (classe `47211`) e, em
   `GET /api/v1/setores/{cnae}/analise`, use `cnae = 47211` e `Municipio = 3136702`.
5. Em `GET /api/v1/empresas/{cnpj}/analise`, use `00000000000191` (Banco do Brasil, dado
   público) para ver o mercado do setor da empresa.
6. Em `POST /api/v1/chat`, envie `{ "pergunta": "Vale a pena ser técnico de enfermagem em Juiz de Fora?" }`.
   Com a IA local, a resposta leva de 20 a 60 segundos (o Ollama precisa estar aberto).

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

TDD: o teste é escrito antes do código. São **666 testes** na API (mais 45 da tela, com Vitest e Testing Library), que rodam em ~1 s, sem internet,
sem banco real e sem IA real.

| Área | Testes | Como |
|---|---|---|
| Models | 181 | Regras puras: validação de códigos (município, CBO, CNAE, CNPJ com dígito verificador), CAGR com anos faltando, detector de salto, mediana, normalização de texto, de-paras (curso → ocupação, nome popular → CNAE), estados e regiões, período citado na pergunta, nomes populares de profissão, meses do CAGED |
| DTOs | 19 | Validação das requisições (`DataAnnotations` e `IValidatableObject`) |
| Integrations | 69 | Clientes HTTP com respostas reais salvas (`HttpFalso` + `Fixtures/`), cache e leitores dos microdados do INEP e do CAGED (amostras com linhas reais) |
| Data | 38 | Busca por nome (municípios, ocupações e setores), formação e saldo do CAGED com EF Core InMemory |
| Services | 130 | Calculadora, tendência, momento atual (CAGED), avaliadores de carreira e de setor, importação do INEP e do CAGED (.7z de amostra) e casos de uso com fontes falsas (NSubstitute) |
| Agent | 139 | Clientes do Ollama e da Anthropic com respostas salvas, extrator, validador de números, teto de gasto, conferência da avaliação e o fluxo do agente com IA falsa (carreira, negócio e CNPJ) |
| Api | 38 | API inteira em memória (`WebApplicationFactory`): rotas, tela do chat, status HTTP, JSON, chat e troca de provedor de IA |

```powershell
dotnet test
```

## Agente de chat (Fase 2)

Fluxo fixo, e não um agente livre: modelos pequenos erram quando decidem sozinhos
várias etapas. A IA faz só duas coisas (entender e redigir); todo o resto é código testado.

```mermaid
sequenceDiagram
    autonumber
    participant U as Usuário
    participant AG as AgenteChat
    participant IA as IModeloLinguagem (Ollama)
    participant R as RepositorioReferencia
    participant S as AnaliseCarreiraService
    participant V as ValidadorNumeros

    U->>AG: "Vale a pena ser técnico de enfermagem em Juiz de Fora?"
    AG->>IA: extrair (prompt extracao.md + esquema JSON)
    IA-->>AG: {carreira, ["Técnico de enfermagem"], "Juiz de Fora", "MG", null}
    AG->>AG: completa anos pela pergunta · limpa campos
    AG->>R: busca cidade e profissão (nome escrito na pergunta tem prioridade)
    R-->>AG: 3136702 · CBO 3222
    AG->>S: ObterAsync("3222", município, anos)
    S-->>AG: veredito + motivos + indicadores
    AG->>IA: redigir (prompt redacao.md + FATOS)
    IA-->>AG: texto
    AG->>V: todo número do texto está nos fatos?
    alt sim
        V-->>AG: ok → usa o texto da IA
    else não, ou IA fora do ar
        V-->>AG: rejeitado → texto padrão (veredito + motivos)
    end
    AG-->>U: resposta + veredito + indicadores + avisos colados pelo código
```

- **Saídas sem IA:** fora do tema, sem cidade, sem profissão, cidade ambígua ou não
  encontrada e pergunta de negócio são respondidas pelo código, sem a 2ª chamada.
- **`ChatResponse`** traz o texto e também o que foi entendido (`entendimento`), o
  veredito estruturado, os indicadores, as fontes e `textoGeradoPorIa`, que indica se o
  texto veio da IA ou do modelo padrão.
- **Limite por IP** com o rate limiter nativo do ASP.NET (`Chat:PerguntasPorHora`, padrão 30).
- **Configuração** na seção `Ia` do `appsettings.json`: modelo, endereço do Ollama,
  raciocínio desligado, timeout de 180 s e limite de tokens da resposta.

### Provedor na nuvem (Fase 2b)

- `AnthropicModeloLinguagem` usa o SDK oficial `Anthropic`: esforço baixo, JSON de formato
  obrigatório (`BetaOutputConfig` + `BetaJsonOutputFormat`) e fallback de recusa no servidor.
- Escolhido por `Ia:Provedor = Anthropic`; chave em `user-secrets` (`Ia:ChaveAnthropic`) ou `ANTHROPIC_API_KEY`.
- Erros do SDK (chave inválida, limite de uso, rede) viram `ModeloIndisponivelException`, então o
  agente se comporta igual com qualquer provedor.

> ⚠️ A chave da API da Anthropic ainda não foi enviada: o provedor só foi testado com respostas gravadas.

## Onde analisar: cidade, estado, região ou Brasil

`Localidade` tem quatro níveis (`Municipio`, `Estado`, `Regiao`, `Brasil`) e o avaliador
recebe a área, não mais uma cidade. `Geografia` guarda os 27 estados e as 5 regiões com os
códigos do IBGE, que são os mesmos do DataViva (`nivel=regiao&loc=2` = Nordeste).

| Pergunta sobre | Comparada com | Se tiver poucos empregos (< 50), a tendência usada é | Concentração (QL) | Formados contados em |
|---|---|---|---|---|
| Cidade | estado e Brasil | do estado | sim | estado |
| Estado | Brasil | do Brasil | sim | estado |
| Região | Brasil | do Brasil | sim | estados da região |
| Brasil | nada | — | não se aplica | Brasil (informativo, sem pontos) |

No chat, o lugar é decidido pelo código, não pela IA (`AgenteChat.ResolverLugarAsync`):
cidade citada → estado escrito na pergunta → região escrita na pergunta → Brasil inteiro,
com o aviso de que a pergunta não citou lugar. A UF que a IA dá só vale se a pergunta citar
o estado; "Piauí" no campo da cidade vira o estado; "São Paulo" sozinho é a cidade, e "estado
de São Paulo" é o estado.

## Formação superior (Fase 3)

```mermaid
flowchart LR
    ZIP["zip do INEP<br/>453 MB, 720 mil linhas"] -->|importar-inep| L["LeitorCensoSuperior<br/>soma por estado e curso<br/>separa cursos públicos gratuitos"]
    L --> T[("formados_curso_uf<br/>curso_publico")]
    T --> F["FonteEducacaoBanco<br/>(IFonteEducacao)"]
    M["CursosDaOcupacao<br/>família CBO → cursos CINE"] --> F
    F --> A["AvaliadorCarreira<br/>formados por 100 empregos<br/>estado vs. Brasil"]
```

- Os microdados são um arquivo anual, não uma API: por isso não há cliente HTTP nem cache.
  O comando lê os CSVs direto de dentro do zip e grava só os totais (importa em ~16 s).
- `CursosDaOcupacao` é um de-para feito à mão (~57 famílias CBO). Cada curso pertence a uma
  família só, e códigos de 4 dígitos valem como prefixo (licenciaturas = `0114`/`0115`).
- Ocupação sem curso ligado (ex.: técnicos) devolve `null`: a formação fica fora da nota e
  a confiança não cai. Censo não importado devolve `SemDado`: a confiança cai para média.

## Negócio e CNPJ (Fase 4)

```mermaid
flowchart LR
    P["pergunta ou rota"] --> B{"CNPJ?"}
    B -->|sim| E["BrasilApiClient<br/>(IFonteEmpresas, cache 7 dias)<br/>sem sócios"]
    E --> C["CNAE principal + cidade"]
    B -->|não| N["NomesDeNegocio + setor_ref<br/>'padaria' → 47211"]
    C --> S["AnaliseSetorService"]
    N --> S
    S --> R["RAIS do setor (DataViva)<br/>população e PIB (SIDRA)"]
    R --> A["AvaliadorSetor<br/>(IAvaliador&lt;DadosSetor&gt;)"]
```

- O mesmo desenho da carreira: novas interfaces (`IFonteSetores`, `IFonteEmpresas`,
  `IFonteRenda`), cache pelo mesmo decorator e um novo avaliador pela `IAvaliador<T>`.
- `TendenciaEmprego` saiu do `AvaliadorCarreira` para ser usada pelos dois avaliadores.
- `ResolucaoArea` (município, UF, região ou Brasil) também é compartilhada pelas duas análises.
- O cliente da BrasilAPI nem desserializa o campo `qsa` (sócios). 404 e 400 viram "CNPJ não
  encontrado" (`SemDado`), não erro da fonte.

## Momento atual: Novo CAGED (Fase 5)

```mermaid
flowchart LR
    Z["12 meses × 3 arquivos .7z<br/>CAGEDMOV, FOR e EXC (~614 MB)"] -->|importar-caged| L["LeitorCaged<br/>soma por mês, cidade e<br/>família CBO / classe CNAE"]
    L -->|"COPY binário"| T[("caged_ocupacao<br/>caged_setor")]
    T --> F["FonteMomentoBanco<br/>(IFonteMomento)<br/>últimos 12 meses"]
    F --> A["MomentoAtual<br/>saldo em % dos empregos da RAIS<br/>alerta se contraria a tendência"]
    A --> C["AvaliadorCarreira"]
    A --> S["AvaliadorSetor"]
```

- Como o INEP, os microdados são arquivos, não uma API: não há cliente HTTP nem cache.
  O importador lê o `.txt` de dentro do `.7z` com a biblioteca SharpCompress, sem extrair.
- No PostgreSQL a gravação usa `COPY` binário do Npgsql (centenas de milhares de linhas por
  arquivo); no provedor em memória dos testes, o `AddRange` do EF Core.
- `MomentoAtual` é compartilhado pelos dois avaliadores e não dá pontos. Ele usa o CAGED da
  mesma área da tendência (a área de cima quando o lugar tem poucos empregos), para o alerta
  comparar coisas iguais.

## Vitrine e publicação (Fase 6)

```mermaid
flowchart LR
    U["Navegador<br/>React + TypeScript + Tailwind<br/>(web/, gerado no wwwroot)"] -->|"POST /api/v1/chat<br/>pergunta + contexto"| RL["Limite por IP<br/>(30 perguntas/hora)"]
    U -->|"GET /ocupacoes, /setores,<br/>/municipios?busca="| B["Busca nos catálogos<br/>(fluxo guiado)"]
    RL --> AG["AgenteChat"]
    AG --> T["ModeloComTetoDeGasto<br/>(Decorator)"]
    T -->|"gasto do dia < teto"| IA["Ollama ou Anthropic"]
    T --> U2[("uso_ia<br/>tokens e custo por dia")]
```

- **Tela:** chatbot em React 19 + TypeScript + Tailwind 4 (Vite), na pasta `web/`. `npm run build`
  gera os arquivos no `wwwroot` da API, que serve tudo num endereço só (o build não vai para o Git;
  sem ele, `/` explica como gerar). Em desenvolvimento, `npm run dev` (porta 5173) repassa `/api` para a API.
  - `conversa/fluxo.ts`: o roteiro da conversa em **funções puras** (estado + ação → novo estado,
    mensagens do robô e a pergunta para a API). Perguntas prontas levam a pessoa ao que o sistema
    sabe responder: profissão ou negócio (busca nos catálogos CBO/CNAE ou sugestões) → lugar
    (Brasil, estado, região ou cidade com busca) → o que quer saber. Depois de cada resposta, sugere
    continuações (comparar com o Brasil, outro lugar, outra profissão ou negócio no mesmo lugar).
  - `conversa/useConversa.ts`: hook que guarda as mensagens, chama a API e aplica o fluxo.
  - Componentes: `CartaoAnalise` (veredito, texto, motivos, números, fontes), `GraficoSerie`
    (Recharts, carregado só quando aparece o primeiro gráfico) e `Interacoes` (botões, busca, CNPJ).
  - Todo texto da API é renderizado pelo React (sem `dangerouslySetInnerHTML`).
- **Contexto da conversa:** cada pergunta vai com o `ContextoConversa` (o entendimento da resposta
  anterior: profissão ou negócio, com o código, e o lugar, com o código IBGE). O **código** do
  `AgenteChat` completa o que a pergunta nova não disser (profissão, negócio ou lugar), e a IA recebe
  só um resumo da conversa para entender a intenção de uma continuação. A cidade que a IA devolver só
  vale se estiver escrita na pergunta nova (ela às vezes copia a do contexto), e "Brasil" escrito vale
  mais que ela. O fluxo guiado manda os códigos escolhidos, então não depende da IA para acertar a
  profissão ou o lugar. A profissão ou o negócio da IA também só valem se estiverem na pergunta nova.
- **Comparação:** `ChatRequest.CompararCom` (botões) ou `comparar_com` (extração) dá o segundo
  lugar; o `AgenteChat` analisa o mesmo assunto nos dois e devolve `ChatResponse.Comparacao`. A
  conclusão é do código (`ConclusaoComparacao`) e a redação usa o prompt `redacao_comparacao`, com as
  mesmas conferências (números, dois números citados e a conclusão na primeira frase). Empresa de
  grande porte (CNPJ) é comparada automaticamente com o setor no Brasil.
- **Ranking de cidades:** `PedidoDeRanking` reconhece "quais cidades…"; `IFonteMomento` ordena as
  cidades da área pelas contratações do CAGED (`ChatResponse.Ranking`), com texto montado pelo código.
- **Estabelecimentos (CEMPRE):** `IFonteEstabelecimentos`, implementada no `SidraClient` (tabela
  9528) com cache pelo mesmo decorator; o `AvaliadorSetor` mede a concorrência por estabelecimento.
- **Transparência:** `Indicador.Calculo` traz a conta de cada indicador (numerador, denominador e
  anos), e a tela lista os valores ano a ano das séries.
- **Teto de gasto:** `ModeloComTetoDeGasto` envolve o modelo de IA (mesmo padrão Decorator do
  cache). Antes de cada chamada soma o gasto do dia (horário de Brasília) na tabela `uso_ia`; no
  teto (`Ia:TetoDiarioUsd`, padrão US$ 2), não chama a IA e o chat responde 503 explicando o
  limite, enquanto as rotas de análise (que não usam IA) continuam funcionando. Depois de cada
  chamada, grava tokens e custo pela tabela de preços oficial (`PrecosIa`; IA local = US$ 0).
- **Limite por IP:** `RateLimiter` do ASP.NET Core, 30 perguntas por hora (`Chat:PerguntasPorHora`).
  Atrás do proxy da hospedagem, `Publicacao:AtrasDeProxy=true` liga o `UseForwardedHeaders`
  para o limite usar o IP real de quem pergunta.
- **Avaliação da IA:** `avaliacao/perguntas.json` (30 perguntas com gabarito) e o comando
  `avaliar-chat`, que roda o chat de verdade e grava `docs/AVALIACAO.md`.
- **CI:** `.github/workflows/ci.yml` compila e roda os testes a cada push (não precisam de
  internet, banco nem IA).
- **Imagem:** `Dockerfile` em duas etapas (SDK para compilar, ASP.NET para rodar), porta 8080,
  usuário sem privilégios. Configuração por variáveis de ambiente:

| Variável | Para quê |
|---|---|
| `ConnectionStrings__Postgres` | Banco PostgreSQL de produção |
| `Ia__Provedor=Anthropic` e `ANTHROPIC_API_KEY` | IA na nuvem (a IA local não roda em hospedagem comum) |
| `Ia__ModeloAnthropic` | Ex.: `claude-haiku-5-5` para custo menor |
| `Ia__TetoDiarioUsd` | Teto diário de gasto com a IA |

  Os dados importados (INEP e CAGED) precisam ser importados também no banco de produção,
  rodando os comandos `importar-inep` e `importar-caged` com a connection string de produção.

### Próximos passos da arquitetura

- Publicar numa hospedagem com PostgreSQL e ligar a IA da Anthropic.

## Como rodar

Pré-requisitos: .NET 10 SDK, Docker Desktop e, para o chat, o Ollama com o modelo baixado
(`ollama pull qwen3.5:4b`).

```powershell
docker compose up -d
```

```powershell
dotnet run --project src/Chatbot.Api --launch-profile http
```

Para a parte de formação (Fase 3), baixe o zip dos microdados do Censo da Educação Superior
no site do INEP e importe uma vez por ano (2019 a 2024; o caminho é um exemplo). Com mais
de um ano importado, a análise mostra também a evolução dos formados:

```powershell
dotnet run --project src/Chatbot.Api -- importar-inep "C:\Downloads\microdados_censo_da_educacao_superior_2024.zip"
```

Para o momento atual (Fase 5), baixe os arquivos `CAGEDMOV`, `CAGEDFOR` e `CAGEDEXC` dos últimos
12 meses no FTP do PDET (`ftp.mtps.gov.br/pdet/microdados/NOVO CAGED/<ano>/<ano><mês>/`), deixe
os `.7z` numa pasta e importe a pasta inteira (~4 min para 36 arquivos):

```powershell
dotnet run --project src/Chatbot.Api -- importar-caged "C:\dados\caged"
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
| IA | Ollama (`qwen3.5:4b`, raciocínio desligado) ou SDK oficial `Anthropic` (`claude-opus-5-5`), ambos com saída estruturada em JSON |
| Proteção de uso | Rate limiter nativo do ASP.NET Core |
