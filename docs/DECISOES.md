# Decisões e registro — "Vale a pena?"

> Histórico de decisões e registro do que foi entregue em cada fase. Visão atual:
> [ARQUITETURA.md](ARQUITETURA.md) e [FASES.md](FASES.md). Pesquisa: [ESTUDO.md](ESTUDO.md). Atualizado em 26/11/2026. Itens marcados com ❓ ainda precisam
> de decisão.

## 1. Resumo das decisões

| Tema | Decisão | Por quê |
|---|---|---|
| Tipo de sistema | **Agente com ferramentas (tool use)**, não RAG clássico | Os dados são números de APIs; a IA pede os dados, o código calcula, a IA explica |
| Plataforma | **.NET 10, ASP.NET Core Web API** | Já é o projeto atual; bom para POO |
| Estilo de API | **REST** (`/api/v1/...`), JSON, erros em `ProblemDetails` | Padrão de mercado, fácil de testar e documentar |
| Fontes de dados (MVP) | **DataViva + SIDRA/IBGE** (+ IBGE Localidades para códigos de cidade) | Gratuitas, sem chave, testadas |
| Banco / cache | **PostgreSQL** (cache + tabelas de apoio) com memória (L1) na frente | Ver seção 5 |
| Acesso ao banco | **EF Core + Npgsql** (migrations) | Padrão .NET, versiona o esquema |
| IA | Interface `IModeloLinguagem` com **dois provedores trocáveis por configuração**: **Ollama local** (desenvolvimento, grátis) e **API da Anthropic** (demo pública) — ver seção 8.1 | Começar sem custo e sem prender o código a um fornecedor |
| Fluxo da IA | **Fluxo fixo em 2 chamadas** (extrair → código calcula → redigir), não loop livre | Modelos locais pequenos erram em loops de ferramentas |
| Modelo de IA | Local: **`qwen3.5:4b` com raciocínio desligado (`think: false`)**, que venceu o teste da seção 8.1. Nuvem: ❓ definir na fase 6 (ver seção 8) | Maior impacto no custo e na velocidade |
| Testes | **xUnit + NSubstitute**, TDD (teste antes do código), JSON reais salvos como *fixtures* | Testes rápidos, sem internet e sem gastar IA |
| Conversa | **Sem estado no servidor** no MVP (o front manda as últimas 3 mensagens, se houver) | Menos tabelas e menos tokens por pergunta |

Por que não usar um agente hospedado (Managed Agents da Anthropic): ele roda o
loop e um contêiner na nuvem da Anthropic e cobra tempo de sessão além dos
tokens. Aqui as ferramentas são código C# nosso, então hospedar o loop na API
é mais simples e mais barato.

## 2. Estrutura de pastas

O `chatbot.csproj` hoje está na raiz. Um projeto de testes não pode ficar dentro
da pasta do projeto principal (o .NET compilaria os testes junto), então a
solução passa a ter `src/` e `tests/`:

```
chatbot/
├─ chatbot.slnx
├─ CLAUDE.md                        regras do projeto para o Claude Code
├─ docker-compose.yml               PostgreSQL local
├─ docs/
│  ├─ ESTUDO.md
│  └─ ARQUITETURA.md
├─ src/
│  └─ Chatbot.Api/
│     ├─ Program.cs                 composição: DI, cache, rate limit, OpenAPI
│     ├─ Controllers/               só recebe HTTP, valida, chama Service, devolve DTO
│     │  ├─ ChatController.cs
│     │  ├─ MunicipiosController.cs
│     │  ├─ OcupacoesController.cs
│     │  └─ AnalisesController.cs
│     ├─ DTOs/                      contratos da API (o que entra e sai em JSON)
│     │  ├─ Requests/
│     │  └─ Responses/
│     ├─ Models/                    domínio: regras e objetos de valor, sem HTTP nem banco
│     │  ├─ Municipio.cs, Ocupacao.cs, SerieTemporal.cs
│     │  ├─ Indicador.cs, Veredito.cs, ResultadoFonte.cs
│     │  └─ Enums/                  NivelVeredito, Confianca, StatusDado
│     ├─ Services/                  casos de uso: orquestram fontes + domínio
│     │  ├─ AnaliseCarreiraService.cs
│     │  ├─ ResolucaoEntidadesService.cs
│     │  └─ Analise/                CalculadoraIndicadores, IAvaliador, AvaliadorCarreira
│     ├─ Integrations/              clientes HTTP das APIs externas (1 pasta por fonte)
│     │  ├─ DataViva/               IFonteEmprego, DataVivaClient, modelos do JSON deles
│     │  ├─ Sidra/                  IFonteDemografia, SidraClient
│     │  └─ Cache/                  decorators com cache (ver seção 5)
│     ├─ Agent/                     a parte de IA
│     │  ├─ IAgente.cs, AgenteClaude.cs   loop de tool use
│     │  ├─ Ferramentas/            IFerramenta + 1 classe por ferramenta
│     │  └─ Prompts/                prompt de sistema (arquivo .md versionado)
│     ├─ Data/                      EF Core
│     │  ├─ AppDbContext.cs
│     │  ├─ Entities/               tabelas (CacheConsulta, MunicipioRef, OcupacaoRef, UsoIa)
│     │  ├─ Repositories/
│     │  └─ Migrations/
│     └─ Configuration/             classes de Options (DataVivaOptions, IaOptions…)
└─ tests/
   └─ Chatbot.Tests/
      ├─ Models/                    regras puras (CAGR, veredito)
      ├─ Services/                  com fontes falsas (NSubstitute)
      ├─ Integrations/              clientes HTTP com respostas salvas
      ├─ Agent/                     loop do agente com IA falsa
      ├─ Api/                       endpoints com WebApplicationFactory
      └─ Fixtures/                  JSON reais do DataViva/SIDRA salvos
```

**Regra de dependência**: `Controllers → Services → (Models, Integrations, Data)`.
`Models` não depende de ninguém. O `Agent` usa os mesmos `Services` que os
controllers, ou seja, **a IA chama exatamente a mesma lógica que a API REST**.

**DTO × Model × Entity** (são três coisas diferentes):
- **DTO**: formato público do JSON. Pode mudar para agradar o front.
- **Model**: a regra de negócio (ex.: `SerieTemporal.CalcularCagr()`).
- **Entity**: a linha da tabela no Postgres.

## 3. Fluxo de uma pergunta

```
POST /api/v1/chat { "pergunta": "Vale a pena ser técnico de enfermagem em Juiz de Fora?" }
  │
  ▼ ChatController ──► IAgente.ResponderAsync()
                         │ 1. envia pergunta + lista de ferramentas ao Claude
                         │ 2. Claude pede: buscar_ocupacao("técnico de enfermagem")
                         │      → ResolucaoEntidadesService → Postgres (busca aproximada) → CBO 3222
                         │ 3. Claude pede: buscar_municipio("Juiz de Fora") → 3136702
                         │ 4. Claude pede: analisar_carreira(3222, 3136702)
                         │      → AnaliseCarreiraService
                         │          → IFonteEmprego (cache → DataViva)
                         │          → IFonteDemografia (cache → SIDRA)
                         │          → CalculadoraIndicadores → AvaliadorCarreira → Veredito
                         │      ← resumo compacto (indicadores + veredito, sem séries brutas)
                         │ 5. Claude escreve a resposta em linguagem simples
                         ▼
ChatResponse { resposta, veredito, indicadores, fontes, dadosSuficientes, sugestao }
```

## 4. API REST (v1)

| Método | Rota | Usa IA? | Fase |
|---|---|---|---|
| GET | `/api/v1/municipios?busca=juiz de fora` | Não | 0 |
| GET | `/api/v1/ocupacoes?busca=enfermagem` | Não | 0 |
| GET | `/api/v1/municipios/{codigoIbge}/perfil` | Não | 0 |
| GET | `/api/v1/ocupacoes/{cbo}/analise?municipio={codigoIbge}&anos=5` | Não | 1 |
| POST | `/api/v1/chat` | **Sim** | 2 |
| GET | `/api/v1/setores/{cnae}/analise?municipio=` | Não | 4 |
| GET | `/api/v1/empresas/{cnpj}/analise` | Não | 4 |
| GET | `/health` | — | 0 |

Convenções:
- Substantivos no plural, `GET` para leitura (pode usar cache HTTP), `POST` só no chat.
- **Falta de dados não é erro**: devolve `200` com `dadosSuficientes: false` e uma `sugestao`.
- `400` (entrada inválida) e `404` (cidade/ocupação inexistente) usam `ProblemDetails`.
- `429` quando o limite de requisições estourar; `503` quando uma fonte externa cair e não houver cache.
- Documentação automática via OpenAPI (já existe no projeto) + uma interface visual (Scalar) para demonstrar no portfólio.

Os endpoints **sem IA** são os mais importantes: dá para testar e mostrar tudo
sem gastar nada, e o front pode exibir a análise mesmo que a IA esteja desligada.

## 5. PostgreSQL e cache

PostgreSQL é uma boa escolha: é gratuito, aparece muito em vaga de emprego, tem
`jsonb` (guarda a resposta da API como veio) e a extensão `pg_trgm` (busca
aproximada de texto: "tecnico enfermagem" encontra "Técnico de enfermagem"
**sem gastar IA**).

### Tabelas

| Tabela | Conteúdo | Para quê |
|---|---|---|
| `cache_consulta` | `chave` (PK), `fonte`, `payload` jsonb, `criado_em`, `expira_em` | Respostas das APIs externas |
| `municipio_ref` | código IBGE, nome, UF, nome normalizado (sem acento) | Resolver nome → código sem chamar API |
| `ocupacao_ref` | família CBO, nome, sinônimos | Resolver nome → CBO com `pg_trgm` |
| `uso_ia` | data, tokens de entrada/saída, modelo, custo estimado | Acompanhar e **limitar** o gasto diário |

`municipio_ref` e `ocupacao_ref` são carregadas uma vez na inicialização (seed)
a partir do IBGE Localidades e dos metadados do DataViva.

### Duas camadas de cache, com o padrão Decorator

```
AnaliseCarreiraService
   └─ IFonteEmprego
        └─ FonteEmpregoComCache   (Decorator: memória → Postgres → API)
             └─ DataVivaClient    (só HTTP, não sabe que existe cache)
```

- **L1, memória** (`IMemoryCache`): respostas repetidas em milissegundos.
- **L2, Postgres**: sobrevive a reinícios do servidor.
- **Validade por tipo de dado** (configurável):

| Dado | Muda com que frequência | Validade do cache |
|---|---|---|
| RAIS (emprego anual) | 1× por ano | 30 dias |
| População/PIB (SIDRA) | 1× por ano | 90 dias |
| Metadados (CBO, CNAE, municípios) | Quase nunca | 180 dias |
| CNPJ (fase 4) | Pode mudar | 7 dias |
| Resposta do chat para a mesma pergunta normalizada | — | 24 h |

Se a fonte externa cair, o sistema serve o cache **vencido** e avisa
"dados de cache de DD/MM", em vez de dar erro.

Desenvolvimento: Postgres via `docker-compose.yml`. Senhas ficam em
`dotnet user-secrets`, nunca no repositório.

## 6. DTOs (contratos da API)

Tudo como `record` (imutável, comparação por valor, pouco código).

### Requests

```csharp
public record ChatRequest(
    string Pergunta,                         // obrigatório, 3 a 500 caracteres
    IReadOnlyList<MensagemDto>? Historico);  // opcional, no máximo 3 mensagens

public record MensagemDto(string Papel, string Texto);   // "usuario" | "assistente"

public record AnaliseCarreiraQuery(          // vem da query string
    string Municipio,                        // código IBGE de 7 dígitos
    int Anos = 5);                           // 2 a 15
```

### Responses

```csharp
public record ChatResponse(
    string Resposta,                         // texto em linguagem simples
    bool DadosSuficientes,
    VereditoDto? Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<FonteDto> Fontes,
    SugestaoDto? Sugestao);                  // preenchido quando DadosSuficientes = false

public record AnaliseCarreiraResponse(
    OcupacaoDto Ocupacao,
    MunicipioDto Municipio,
    VereditoDto Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series,          // para gráficos no front
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos);           // "RAIS cobre só emprego formal", etc.

public record VereditoDto(
    string Nivel,                            // "verde" | "amarelo" | "vermelho"
    string Rotulo,                           // "Boa aposta" | "Depende" | "Cuidado"
    int Pontos,
    string Confianca,                        // "alta" | "media" | "baixa"
    IReadOnlyList<string> Motivos);          // frases curtas que explicam a nota

public record IndicadorDto(
    string Codigo,                           // "cagr_emprego_local"
    string Nome,                             // "Crescimento do emprego (5 anos)"
    decimal? Valor,
    string Unidade,                          // "%", "R$", "pessoas", "indice"
    string Status,                           // "ok" | "parcial" | "sem_dado"
    string? Interpretacao,                   // "crescendo acima da média do Brasil"
    string Fonte);

public record SerieDto(string Nome, string Unidade, IReadOnlyList<PontoSerieDto> Pontos);
public record PontoSerieDto(int Ano, decimal Valor);

public record MunicipioDto(string Codigo, string Nome, string Uf);
public record OcupacaoDto(string CboFamilia, string Nome);

public record FonteDto(
    string Nome,                             // "RAIS via DataViva"
    string Referencia,                       // endpoint ou tabela SIDRA
    string Periodo,                          // "2020–2025"
    DateTimeOffset ConsultadoEm,
    bool DoCache);

public record SugestaoDto(
    string Motivo,                           // por que não deu para responder
    IReadOnlyList<string> DadosDisponiveis,  // o que dá para mostrar
    string ModeloPergunta);                  // "Como está o emprego de [ocupação] em [cidade]?"
```

## 7. Testes (TDD)

Ordem de escrita: **teste vermelho → código mínimo → refatora**, de dentro para fora:

| # | Camada | Exemplos de testes | Depende de |
|---|---|---|---|
| 1 | `Models` | CAGR de 100→121 em 2 anos = 10%; série com zero não quebra; veredito 🟢 com pontos ≥ 3; volume < 50 baixa a confiança | Nada |
| 2 | DTOs/validação | Pergunta vazia → 400; município com 6 dígitos → 400; `Anos` fora de 2..15 → 400 | Nada |
| 3 | `Integrations` | `DataVivaClient` converte o JSON salvo em `SerieTemporal`; resposta `{}` vira `sem_dado`; timeout vira `ResultadoFonte.Falha` | Fixtures JSON + `HttpMessageHandler` falso |
| 4 | Cache (Decorator) | 2ª chamada não toca na API; cache vencido é usado se a API cair | Fakes |
| 5 | `Services` | Análise completa com fontes falsas; falta de RAIS → `DadosSuficientes = false` + sugestão | NSubstitute |
| 6 | `Agent` | Loop para após 5 voltas; ferramenta com erro devolve `is_error`; número que não veio de ferramenta não aparece | IA falsa (interface `IAgente`/cliente simulado) |
| 7 | API | `GET /ocupacoes/3222/analise?municipio=3136702` → 200 com JSON no formato do DTO | `WebApplicationFactory` |

Nenhum teste chama a internet nem a IA de verdade. Testes de integração com
Postgres real (Testcontainers) ficam opcionais, para depois.

## 8. Custo: onde está e como cortar

**Gratuito:** DataViva, SIDRA, IBGE, BrasilAPI, PostgreSQL, .NET, GitHub Actions
(para rodar os testes). **O único custo real é a IA.**

### Estimativa por pergunta

Cerca de 3 chamadas ao modelo, ~10 mil tokens de entrada e ~1 mil de saída no
total (estimativa grosseira, precisa ser medida):

| Modelo | Preço (entrada / saída por 1M tokens) | Custo aprox. por pergunta | 1.000 perguntas |
|---|---|---|---|
| Claude Opus 5.5 (`claude-opus-5-5`) | US$ 4 / US$ 20 | ~US$ 0,06 | ~US$ 60 |
| Claude Sonnet 5.5 (`claude-sonnet-5-5`) | US$ 2 / US$ 10 | ~US$ 0,03 | ~US$ 30 |
| Claude Haiku 5.5 (`claude-haiku-5-5`) | US$ 0,10 / US$ 0,50 | ~US$ 0,0015 | ~US$ 1,50 |

❓ **Decisão pendente:** qual modelo usar. O modelo fica em `appsettings.json`
(`Ia:Modelo`), então dá para trocar sem mexer no código e comparar a qualidade
com as mesmas perguntas de teste.

### Medidas para baixar o custo (já previstas na arquitetura)

1. **Endpoints sem IA** para tudo que é cálculo. A IA só entra no `/chat`.
2. **Resolver nomes no Postgres** (`pg_trgm`) antes de perguntar à IA, o que economiza voltas do loop.
3. **Mandar à IA só o resumo** (indicadores + veredito), nunca a série inteira de 20 anos.
4. **Limites**: no máximo 5 voltas por pergunta, `MaxTokens` controlado, esforço de raciocínio baixo (`Effort.Low`), pergunta com até 500 caracteres.
5. **Cache de resposta** para perguntas iguais (normalizadas) por 24 h.
6. **Prompt caching** no prompt de sistema e nas ferramentas, que se repetem em toda chamada (só funciona a partir de um tamanho mínimo de prompt; conferir com `CacheReadInputTokens`).
7. **Rate limit** por IP (middleware nativo do ASP.NET): ex. 10 perguntas/hora. Protege contra abuso quando o link estiver público no portfólio.
8. **Teto diário de gasto**: a tabela `uso_ia` soma os tokens do dia. Passou do limite, o chat responde em "modo econômico" (devolve a análise estruturada sem texto da IA).

### 8.1 IA local com Ollama (decidido em 26/11/2026)

Começamos com IA local, de graça. Teste feito no notebook do projeto (Ryzen 7
5700U, 17,8 GB de RAM utilizável, sem GPU dedicada) com `qwen2.5-coder:7b`
(Q4_K_M, 4,7 GB):

| Tarefa | Resultado | Tempo |
|---|---|---|
| Entender a pergunta (achar ocupação e cidade) | ✅ Acertou as duas, **mas devolveu como texto**, não no campo `tool_calls` | ~29 s |
| Explicar os números em português | ✅ Usou só os números dados. ⚠️ Exagerou ("significativamente acima" para 8%) e esqueceu o aviso da RAIS | ~24 s |
| Velocidade | ~5 tokens/s (só CPU) | ~50 s por pergunta |

**Conclusões que mudam o desenho:**
1. **Fluxo fixo em vez de loop livre.** Modelo pequeno não é confiável para
   decidir sozinho várias chamadas de ferramenta. Então:
   - **Chamada 1, extrair:** a IA devolve um JSON validado por esquema
     (`{intencao, ocupacao, municipio, anos}`), usando o parâmetro `format` do
     Ollama (saída estruturada). Funciona bem mesmo em modelo pequeno.
   - **Código C#:** resolve nomes (Postgres), busca dados e calcula o veredito.
   - **Chamada 2, redigir:** a IA explica o resultado.
2. **Avisos obrigatórios são colados pelo código**, não pedidos à IA (fonte,
   "só emprego formal", "não é recomendação de investimento").
3. **Validação da resposta:** o código confere se todo número no texto da IA
   existe nos indicadores. Se não existir, usa um texto padrão montado por
   template.
4. **Modelo local escolhido: `qwen3.5:4b`.** Comparação feita com o fluxo novo
   (extração com esquema JSON + redação), `temperature: 0`, modelo já carregado:

   | Teste | `qwen2.5-coder:7b` | `qwen3.5:4b` (`think: false`) |
   |---|---|---|
   | Velocidade | 3,5–4,2 tok/s | **7,0 tok/s** |
   | Extrair "técnico de enfermagem em Juiz de Fora" | ✅ 16 s | ✅ **10 s** |
   | Extrair "moço do caixa… em BH… últimos 10 anos" | ⚠️ "caixa", "BH" (não expandiu) | ✅ "Caixeiro", **"Belo Horizonte"**, 10 anos |
   | Pergunta fora do escopo (bolo de cenoura) | ✅ | ✅ |
   | Redação | ❌ Confundiu ("a confiança média é verde"), omitiu o Brasil e a fonte | ✅ Correta, comparou com o Brasil e citou a fonte. ⚠️ Leve exagero ("crescimento acelerado") |
   | Tempo total por pergunta | ~44 s | **~34 s** |

   Observações: o nome da ocupação ainda chega informal ("Caixeiro" em vez de
   "Operador de caixa", CBO 4211), então a busca aproximada no Postgres com
   sinônimos continua necessária. O `qwen3.5:4b` tem raciocínio (thinking), que
   deve ficar **desligado** para manter a velocidade. Evitar `qwen3.8:27b`, que
   não cabe com folga na RAM junto com Postgres e IDE, e os modelos `:cloud`,
   que rodam nos servidores do Ollama (não são locais).
5. **IA local serve para desenvolver, não para a demo pública**: depende do PC
   ligado e de ~50 s por resposta. Para o portfólio online, trocar o provedor
   para a API da Anthropic só na configuração (`Ia:Provedor`).

```
IModeloLinguagem                     ← Services e Agent dependem só disto
 ├─ OllamaModeloLinguagem           (HTTP para localhost:11434/api/chat)
 └─ AnthropicModeloLinguagem        (SDK oficial `Anthropic`)

appsettings.Development.json → "Ia": { "Provedor": "Ollama", "Modelo": "qwen3.5:4b", "Raciocinio": false }
appsettings.Production.json  → "Ia": { "Provedor": "Anthropic", "Modelo": "..." }
```

Isso também facilita os testes: nos testes entra um `IModeloLinguagem` falso.

Hospedagem: Postgres e .NET têm planos gratuitos em vários provedores. Escolher
na hora do deploy (fase 6), porque esses planos mudam com frequência.

## 9. Outras melhorias incluídas

| Melhoria | Como | Ganho |
|---|---|---|
| Resiliência nas chamadas HTTP | `Microsoft.Extensions.Http.Resilience` (retry, timeout, circuit breaker) | DataViva instável não derruba o chat |
| Configuração tipada | Options pattern + `user-secrets` para a chave da IA | Nada sensível no Git |
| Erros padronizados | `ProblemDetails` | Front trata erros de um jeito só |
| Health check | `/health` verificando Postgres e DataViva | Mostra maturidade no portfólio |
| Log de uso da IA | Tokens e custo por requisição na tabela `uso_ia` | Saber quanto cada pergunta custa |
| CI | GitHub Actions rodando `dotnet test` a cada push | Selo "build passing" no README |
| Aviso legal | Rodapé fixo: "análise educativa, não é recomendação de investimento"; não exibir sócios de CNPJ (LGPD) | Segurança jurídica |

## 10. Plano de execução

| Fase | Entregas | Pronto quando |
|---|---|---|
| **0 — Base** ✅ | Reorganizar em `src/` + `tests/`; Docker Postgres; EF Core + migrations; `municipio_ref`/`ocupacao_ref`; clientes DataViva e SIDRA com cache; endpoints de busca e perfil | ✅ Concluída em 26/11/2026 — ver seção 11 |
| **1 — Cérebro** ✅ | `SerieTemporal`, `CalculadoraIndicadores`, `AvaliadorCarreira`, `AnaliseCarreiraService`, endpoint de análise | ✅ Concluída em 26/11/2026 — ver seção 12 |
| **2 — Agente** ✅ | `IModeloLinguagem` + `OllamaModeloLinguagem`, fluxo extrair → calcular → redigir, validação de números, resposta "sem dados" | ✅ Concluída em 26/11/2026 — ver seção 13 |
| 2b — Nuvem | `AnthropicModeloLinguagem` + limites de custo | Mesmo chat trocando só a configuração |
| 3 — Educação | INEP → Postgres; tabela curso→CBO | "Muita gente se formando?" |
| 4 — Negócio | BrasilAPI, `AvaliadorSetor` | Análise por CNAE/CNPJ |
| 5 — Agora | CAGED mensal | "Está contratando nos últimos 12 meses?" |
| 6 — Vitrine | Front com gráficos, ~30 perguntas de avaliação, deploy, CI | Link no portfólio |

## 11. Registro da Fase 0 (26/11/2026)

**Entregue:** 116 testes automatizados (Models, validação de DTOs, clientes HTTP com
respostas reais salvas, cache, repositório, services e endpoints ponta a ponta).

| Endpoint | Exemplo real |
|---|---|
| `GET /api/v1/municipios?busca=juiz de fora` | Juiz de Fora, 3136702 |
| `GET /api/v1/ocupacoes?busca=tecnico enfermagem` | Família 3222, "Técnico de enfermagem" |
| `GET /api/v1/ocupacoes/3222/emprego?municipio=3136702&anos=5` | 5.958 empregos (2025), +4,9%/ano, R$ 3.448,52, 112,6% da média da cidade |
| `GET /api/v1/municipios/3106200/perfil` | BH: 2.415.451 hab., 1.646.272 empregos formais |
| `GET /health` | `Healthy` |

**Medições:** 1ª consulta ~1,7 s (vai ao DataViva/IBGE); repetida ~9 ms (cache).
Carga inicial: 5.571 municípios (IBGE) e 2.694 ocupações CBO (DataViva).

**Ajustes em relação ao plano:**
- PostgreSQL do Docker na porta **5433**, porque a 5432 já tem um PostgreSQL 18 instalado no Windows.
- Busca de nomes usa texto normalizado + "todas as palavras contidas". A tolerância a erro de
  digitação (`pg_trgm`) fica para quando houver necessidade.
- Os services rodam as consultas às fontes **em sequência**: os decorators de cache
  compartilham o mesmo `DbContext`, que não aceita uso paralelo.

**Achado para a Fase 1:** cidades pequenas geram números enganosos. Ex.: analistas de TI
(2124) em Serra do Salitre (MG) têm 5 empregos e "+20,1% ao ano". A regra de **volume mínimo**
(confiança baixa abaixo de ~50 vínculos, e comparar com a UF) é obrigatória no avaliador.

## 12. Registro da Fase 1 (26/11/2026)

**Entregue:** `GET /api/v1/ocupacoes/{cbo}/analise?municipio={codigoIbge}&anos=5`, com
161 testes automatizados no total.

O service busca 6 séries (ocupação na cidade, no estado e no Brasil; total de empregos da
cidade e do Brasil; IPCA) e entrega ao `AvaliadorCarreira`. Só a série da cidade é
obrigatória: se outra fonte falhar, o indicador correspondente fica `sem_dado` e a
confiança cai. Na primeira consulta de uma cidade leva alguns segundos; repetida, ~20 ms (cache).

### Regras do veredito (`RegrasCarreira`, configuráveis na seção `RegrasCarreira` do appsettings)

| Indicador | Cálculo | Pontos |
|---|---|---|
| Tendência do emprego | CAGR dos vínculos no período (cidade; estado se a cidade tiver < 50 vínculos) | > 3,0%/ano: **+2** · 0 a 3,0%: **+1** · < 0: **−2** |
| Salário vs. média da cidade | salário médio da ocupação ÷ salário médio de todos os empregos da cidade | ≥ 120: **+1** · < 80: **−1** |
| Ganho real do salário | CAGR do salário corrigido pelo IPCA (média anual do índice) | > 1,0%/ano: **+1** · < −1,0%: **−1** |
| Concentração (quociente locacional) | (ocupação ÷ total na cidade) ÷ (ocupação ÷ total no Brasil) | ≥ 1,2: **+1** (0 se o emprego estiver caindo) · < 0,5: **−1** |

- **Veredito:** ≥ 3 pontos 🟢 "Boa aposta" · 0 a 2 🟡 "Depende" · < 0 🔴 "Cuidado".
- **Confiança:** alta com os 4 indicadores; média com 2–3; baixa com poucos empregos na
  cidade, só 1 indicador ou série com menos de 3 anos.
- As regras comparam o valor **arredondado que o usuário vê** (ex.: "3,0%"), para o texto
  e a pontuação nunca discordarem.
- Informativos (sem pontos): empregos na cidade, crescimento no Brasil, salário médio,
  parte dos empregos da cidade.
- Ajuste feito com dados reais: ser "polo" de uma profissão que está encolhendo não soma
  ponto (caso telemarketing em São Paulo).

### Resultados reais (RAIS 2020–2025)

| Pergunta | Veredito | Destaques |
|---|---|---|
| Técnico de enfermagem em Juiz de Fora | 🟢 4 pts, alta | +4,9%/ano; salário 12,6% acima da média; +2,0%/ano acima da inflação; polo (1,6×) |
| Analista de TI em São Paulo | 🟢 5 pts, alta | +8,0%/ano; salário R$ 10.979 (109% acima da média); polo (3,1×) |
| Analista de TI em Serra do Salitre (MG) | 🟡 2 pts, **baixa** | 5 empregos na cidade: usa a tendência de MG (+6,9%); profissão rara na cidade |
| Operador de caixa em Belo Horizonte | 🟡 0 pts, alta | +1,0%/ano (Brasil 3,3%); salário 53,5% abaixo da média |
| Telemarketing em São Paulo | 🔴 −2 pts, alta | −10,9%/ano; salário 62,9% abaixo da média |

### Ainda falta (próximas fases)
- Concorrência por vagas (quantas pessoas se formam na área): Fase 3, com o INEP. O
  bot já avisa que isso ainda não é avaliado.
- A IA que traduz essa resposta em conversa: Fase 2.

## 13. Registro da Fase 2 (26/11/2026)

**Entregue:** `POST /api/v1/chat` com IA local (Ollama, `qwen3.5:4b`, raciocínio
desligado), 222 testes no total. Detalhes do fluxo em [ARQUITETURA.md](ARQUITETURA.md)
e resultados reais em [FASES.md](FASES.md).

**Decisões tomadas durante a fase:**
- **Fluxo fixo em 2 chamadas** (extrair → código → redigir), sem loop de ferramentas.
- **Saída estruturada** (campo `format` do Ollama com esquema JSON) na extração.
- **O código corrige a IA:** período lido da pergunta quando a IA esquece; nome de
  profissão escrito na pergunta tem prioridade; palavras da pergunta como plano B na
  busca da profissão; UF deduzida pela IA só vale se bater com a cidade.
- **Validador de números:** texto da IA com número que não está nos fatos é descartado
  e substituído pelo texto padrão (veredito + motivos).
- **Avisos colados pelo código** (emprego formal, "não é recomendação", confiança baixa).
- **Motivos reescritos por extenso** ("menos que a média do Brasil"), porque a forma
  curta "(abaixo do Brasil: X%)" foi lida ao contrário pela IA.
- **Rate limit** de 30 perguntas por hora por IP.
- **`ChatRequest` sem histórico** por enquanto: cada pergunta é independente (menos
  tokens e nenhum estado no servidor).

**Desempenho medido:** ~45–50 s por pergunta completa e ~15 s quando a resposta sai sem
a 2ª chamada (CPU Ryzen 7 5700U, sem GPU).

**Limite conhecido:** frases sem números não são verificáveis automaticamente; a resposta
sempre traz também o veredito e os motivos estruturados, gerados pelo código.

## 14. Ajustes depois do caso de Picos e Fase 2b (26/11/2026)

**Caso:** técnicos de enfermagem em Picos (PI) saíram 🟢 com confiança alta e "+28,9% ao
ano", mas o emprego ficou estável de 2020 a 2023 e saltou +121% só em 2025; o salário real
saltou +30% só em 2023 (provável piso nacional da enfermagem).

**Decisões:**
- **Detector de salto** em `SerieTemporal.DetectarSalto`: um ano que varia ≥ 40%
  (emprego) ou ≥ 20% (salário real) e explica ≥ 50% da variação do período (em log).
- Com salto, os **pontos usam a mediana das variações anuais** (ritmo típico); o número do
  período continua visível, o motivo explica o salto e a confiança fica no máximo média.
- Participação acima de 1,5 é tratada como série que oscila, não como salto.
- `participacao_emprego_cidade` saiu dos fatos da IA (foi lida como "mercado pequeno").
- O prompt de redação só termina com alerta se algum motivo trouxer um.
- Validação: Picos agora fica 🟢 com confiança **média** e os dois alertas; os cinco casos
  anteriores ficaram iguais.

**Fase 2b:**
- `AnthropicModeloLinguagem` com o SDK oficial (`Anthropic` 13.14.0), escolhido por `Ia:Provedor`.
- Modelo padrão `claude-opus-5-5`, esforço baixo, JSON de formato obrigatório e fallback de
  recusa no servidor; `Ia:Modelo` foi renomeado para `Ia:ModeloOllama`.
- `user-secrets` habilitado no projeto para a chave (`Ia:ChaveAnthropic`).
- **Pendente:** teste com chave real e teto diário de gasto.
- ⚠️ **A chave da API da Anthropic não foi enviada** pelo dono do projeto: o provedor só
  foi testado com respostas gravadas. A API registra um aviso ao iniciar se
  `Ia:Provedor` for `Anthropic` sem `Ia:ChaveAnthropic` nem `ANTHROPIC_API_KEY`.

## 15. Registro da Fase 3 — Educação (26/11/2026)

**Fonte:** microdados do Censo da Educação Superior 2024 (INEP), zip de 457 MB baixado com
autorização do dono do projeto. O DataViva só tem ensino superior de 2009 a 2014. Não há
API: o comando `importar-inep` lê os CSVs (Latin-1, ";") direto do zip e grava os totais
em `formados_curso_uf` e `curso_publico` (~16 s).

**Decisões:**
- Ensino a distância conta: no arquivo de 2024 cada polo tem seu município, então os
  formados a distância entram no estado onde estudaram. Cursos sem município (473
  formados) entram só no total do Brasil. Cursos sequenciais ficam de fora.
- De-para curso → família CBO feito à mão (`CursosDaOcupacao`), um curso por família.
- Pontos pela **comparação com o Brasil na mesma profissão** (≥ 1,5× → −1; ≤ 0,67× → +1),
  não por limite fixo: a razão formados/empregos formais vai de 9 (Pedagogia) a 77
  (Direito) no próprio Brasil, por causa do trabalho autônomo fora da RAIS.
- "Estudar de graça": só rede pública **e** gratuita; presencial primeiro, até 5 cursos.
- Ocupação sem curso ligado: formação fica fora e a confiança não cai (antes, todas as
  respostas avisavam "ainda não avaliamos quantas pessoas se formam").
- A confiança alta passou a exigir todos os indicadores **que se aplicam**.

**Ajuste no detector de salto:** salário real dos enfermeiros em Picos (+29%, +21%, +13%,
−11%, −15%) era marcado como salto, embora o ritmo típico (12,7%) fosse maior que a
média (6,1%). Agora o salto só conta quando empurra a média para longe do ritmo típico.
Os seis casos reais anteriores mantiveram o veredito.

**Aviso registrado:** a chave da API da Anthropic não foi enviada; a Fase 2b segue sem
teste com a IA real.

**Testes:** 282 passando.

## 16. Cidade, estado, região ou Brasil (26/11/2026)

**Caso:** *"Vale a pena estudar para o setor de desenvolvimento no Piauí?"* respondia
"Em qual cidade?". O dono do projeto pediu para trabalhar com cidade, estado, região e país.

**Decisões:**
- `NivelLocalidade.Regiao` e `Geografia` (27 estados e 5 regiões com os códigos do IBGE).
  O DataViva aceita `nivel=regiao&loc=1..5`; a soma das 5 regiões bate com o total do Brasil.
- `DadosCarreira` recebe a área (`Localidade`) e a série "de cima": estado para cidade,
  Brasil para estado e região, nenhuma para o Brasil. O avaliador escreve "em PI", "no
  Nordeste", "no Brasil" e "o estado concentra…" conforme o nível.
- `GET /analise` aceita `municipio`, `uf` ou `regiao` (só um; sem nenhum, o Brasil). A
  resposta troca `municipio` por `local` (`nivel`, `codigo`, `nome`).
- No Brasil: sem concentração e sem pontos para formados (não há com quem comparar). A
  confiança alta exige só os indicadores que se aplicam.
- No chat, o código decide o lugar: cidade citada, estado escrito na pergunta, região
  escrita na pergunta ou Brasil (com aviso). A UF da IA só vale se a pergunta citar o
  estado; "São Paulo" sozinho é a cidade.
- Erros da IA local nos testes reais viraram regras: a razão de formados sem comparação
  não vai para a IA, e o prompt diz que "onde estudar de graça" não muda o mercado.

**Testes:** 352 passando. Os casos reais anteriores (Juiz de Fora, Picos…) mantiveram o veredito.

## 17. Censos de 2019 a 2023 e evolução dos formados (27/11/2026)

**Pedido:** importar os Censos da Educação Superior de 2019 a 2023 (antes só havia 2024).

**Decisões:**
- O importador aceita os formatos antigos: arquivo `MICRODADOS_CADASTRO_IES` (até 2021) e
  coluna `CO_CINE_ROTULO2` (2020). Os totais importados batem com a soma direta dos CSVs.
- A CINE foi revisada em 2024 (14 códigos de computação mudaram). Os anos antigos são
  gravados com o código de 2024 (`CursosDaOcupacao.CodigoAtual`), para o de-para continuar
  único e a série ser comparável.
- Novo indicador `variacao_formados`: formados do primeiro ao último Censo na área,
  comparados com os empregos formais da mesma área nos mesmos anos. **Sem pontos**, para não
  contar a concorrência duas vezes; os vereditos reais não mudaram. Se os empregos têm um
  salto no período, a frase não tira conclusão.

**Não testado:** a redação da IA local com a frase nova (o Ollama estava fechado).

**Testes:** 368 passando.

## 18. Registro da Fase 4 — Negócio e CNPJ (27/11/2026)

**Decisões:**
- Setor no nível de **classe CNAE (5 dígitos)**, o nível da RAIS no DataViva. O catálogo
  (subclasses de 7 dígitos) vai para a tabela `setor_ref`, carregada na primeira execução.
- Busca: subclasses e classes por texto normalizado, plural simples ("padarias" → "padaria")
  e uma lista de nomes populares (`NomesDeNegocio`), porque a CNAE não usa "farmácia",
  "academia" nem "pet shop".
- `AvaliadorSetor` separa quem vende para o morador (comércio e serviços: habitantes por
  emprego e PIB por habitante) de quem vende para fora (indústria, agro: concentração). Tudo
  comparado com o Brasil, nunca por limite fixo. Verde a partir de 2 pontos (máximo 4).
- `TendenciaEmprego` e `ResolucaoArea` saíram da carreira para serem usadas pelas duas
  análises (sem mudar nenhum resultado: os testes da carreira continuaram passando).
- CNPJ: validado com os dígitos verificadores antes de chamar a Receita (400 se inválido);
  404/400 da BrasilAPI viram "não encontrado"; cache de 7 dias. O cliente não lê os sócios
  (`qsa`) nem contatos. A BrasilAPI limita clientes sem identificação: o cliente manda um
  User-Agent genérico do projeto.
- O chat ganhou o campo `setor` na extração e um prompt de redação próprio para negócio.
  CNPJ escrito na pergunta é achado pelo código (não pela IA) e força a intenção "negócio".
- Comparação "1,6% mais que a média do Brasil (1,6%)" virou "igual à média do Brasil"
  quando os números arredondados são iguais (vale também para a carreira).

**Não testado:** o chat de negócio com a IA real (o Ollama estava fechado); só com IA falsa.

**Testes:** 481 passando.

## 19. Correções do chat com perguntas reais (28/11/2026)

- **Negócio "padaria em Picos":** veredito amarelo e a IA abriu com "O mercado exige cuidado"
  (frase de exemplo do prompt). Agora os fatos dizem com que frase começar e o código descarta
  o texto que usa a frase de outro veredito. Empregos passaram a ser explicados como tamanho do
  setor, e o salário como o que o setor paga.
- **"Empresa de construir software":** a busca exigia todas as palavras no nome da CNAE.
  Palavras genéricas ("empresa", "negócio") são ignoradas e "software" entrou nos nomes populares.
- **"Desenvolvedor":** caía em Técnicos de desenvolvimento (3171, 104 mil empregos, em queda),
  quando a maior parte dos desenvolvedores está em Analistas de TI (2124, 490 mil, crescendo
  7,3% ao ano). `NomesDeProfissao` resolve antes do catálogo, com aviso das duas famílias.
- **"De 2020 a 2026":** a IA calculava anos = 6 e a análise ia de 2019 a 2025. O código lê os
  anos da pergunta (`Periodo`) e avisa quando os dados não chegam ao ano pedido.

## 20. Registro da Fase 5 — Agora (CAGED) (28/11/2026)

**Decisões:**
- Microdados do PDET em vez de painel ou API de terceiros: são a fonte oficial e cobrem
  cidade × CBO × CNAE. Importados por comando, como o INEP (sem cliente HTTP nem cache).
- `.7z` lido direto com SharpCompress (sem extrair 450 MB por mês) e gravado com `COPY` binário.
- Uma linha por arquivo de origem; as consultas somam. Isso torna a reimportação simples e
  permite que FOR e EXC corrijam meses anteriores sem reescrever linhas de outros arquivos.
- Janela: os 12 meses que terminam no mês mais recente do CAGEDMOV importado.
- Indicador informativo, sem pontos, com alerta quando contraria a tendência da RAIS. Limite
  de ±0,5% dos empregos para não chamar de "contratando" um saldo que é só ruído.
- A IA recebe o saldo como mais um motivo; o prompt pede para não misturar o período do CAGED
  (12 meses) com o da RAIS (anos).

**Testado com dados reais:** 36 arquivos (out/2025 a set/2026) importados; 8 casos conferidos
(tabela em FASES.md); chat com Ollama citando o saldo e a fonte "Novo CAGED".

**Testes:** 567 passando.

## 21. Registro da Fase 6 — Vitrine (28/11/2026)

**Decisões:**
- Tela como página estática dentro da própria API (`wwwroot`, JavaScript sem framework e
  Chart.js), em vez de um projeto de front-end separado: um só serviço para publicar, e o foco
  do curso continua no C#. O `ChatResponse` passou a trazer as séries para os gráficos.
- Teto de gasto como Decorator do `IModeloLinguagem` (`ModeloComTetoDeGasto`), igual ao cache
  das fontes: o agente não sabe que existe teto. Custo estimado pela tabela de preços oficial;
  modelo desconhecido usa o preço mais alto, para errar para o lado seguro. O "dia" é o de Brasília.
- Avaliação com gabarito (o que a IA deveria entender) e conferência automática; o relatório
  `docs/AVALIACAO.md` é gerado pelo comando `avaliar-chat`, rodando o chat de verdade.
- A 1ª rodada (26/30) virou correções no código, não só no prompt: "eletricista" no de-para,
  negócio sem negócio vira carreira, e a abertura do texto de carreira é conferida como já era no
  negócio. 2ª rodada: 30/30.
- Leitura manual das respostas achou erros de sentido no negócio que a conferência não mede
  (ver FASES.md). Registrado como limite, com o próximo passo.
- Publicação preparada sem escolher hospedagem: `Dockerfile` (testado contra o banco local), CI
  do GitHub Actions e documentação da API pública (Swagger também em produção, por ser portfólio).
  `UseForwardedHeaders` atrás de proxy para o limite por IP funcionar.

**Falta:** escolher a hospedagem, criar o repositório no GitHub, ligar a IA da Anthropic com
chave e teto, e importar INEP e CAGED no banco de produção.

**Testes:** 605 passando.

## 22. Texto de negócio precisa citar dois números (28/11/2026)

- A leitura manual da avaliação mostrou que, sem números, a IA local trocava o sentido das
  frases de negócio. Agora o texto de negócio precisa citar pelo menos dois números dos motivos
  (`ValidadorNumeros.NumerosCitados`); senão vale o texto padrão do código. Só no negócio: na
  carreira os textos estavam certos.
- Não reavaliado com a IA real ainda: o efeito esperado é trocar texto errado por texto padrão.

**Testes:** 614 passando.

## 23. Chatbot em React com fluxo guiado e contexto (28/11/2026)

**Decisões:**
- A página em JavaScript puro virou um chatbot em **React + TypeScript + Tailwind** (Vite), na
  pasta `web/`. O build vai para o `wwwroot` da API: continua um só serviço para publicar. O build
  não é versionado; o Dockerfile e o CI geram.
- **Fluxo guiado** com perguntas prontas, porque o sistema responde bem a um conjunto conhecido de
  perguntas (profissão ou negócio × lugar). Os botões mandam os códigos escolhidos (CBO, CNAE,
  IBGE), então a profissão e o lugar não dependem da IA. A busca mostra os títulos oficiais, o que
  resolve casos como "eletricista" (a busca escrita caía em técnicos marítimos).
- **Contexto da conversa** mandado pela tela a cada pergunta (`ContextoConversa`), em vez de guardar
  sessão no servidor: a API continua sem estado e fácil de escalar. O código completa o que a
  pergunta não disser; a IA só recebe um resumo para entender a intenção da continuação.
- Lógica da conversa em funções puras (`fluxo.ts`), testadas sem tela; componentes só desenham.
  Testes da tela com Vitest + Testing Library (fetch simulado), no mesmo espírito dos testes da API.
- Gráficos com Recharts, carregados sob demanda (a biblioteca é ~110 kB compactada).

**Testes:** 619 na API e 36 na tela.

## 24. Comparação entre lugares e empresas de grande porte (28/11/2026)

Casos reais na tela nova:
- "Compare o mercado de Picos e Teresina… nessa área" (conversa sobre o negócio de software)
  analisou só Picos e trocou o assunto para a profissão analista de TI: a IA devolveu
  "desenvolvedor", que não estava na pergunta.
- O CNPJ da Magazine Luiza deu "Cuidado" pelo varejo em Franca, onde fica a sede: lá, boa parte
  dos empregos do setor é da própria empresa, e a queda de 7,9% ao ano reflete mais ela que o mercado.

**Decisões:**
- Com conversa em andamento, a profissão ou o negócio da IA só valem se estiverem escritos na
  pergunta nova; senão continua o assunto da conversa (`ManterAssuntoDaConversa`).
- **Comparação entre dois lugares**: o segundo lugar vem dos botões (com código) ou da pergunta
  (`comparar_com` na extração, conferido no texto). O mesmo assunto é analisado nos dois lugares e a
  conclusão é do código (`ConclusaoComparacao`, pelos pontos do veredito: 2+ pontos de diferença
  "parece melhor", 1 "um pouco à frente", 0 "parecidos"). A IA começa pela conclusão; se não
  começar, ou se não citar dois números dos motivos, vale o texto padrão. A tela mostra os dois
  lugares lado a lado (`CartaoComparacao`), e "Comparar com o Brasil" virou uma comparação de verdade.
- **Empresa de grande porte** (porte "DEMAIS" na Receita): a análise do CNPJ inclui o setor no
  Brasil inteiro, vira uma comparação cidade × Brasil e ganha um aviso de que a cidade da sede
  pode refletir a própria empresa.
- Pequenas correções: confiança "média" com acento no texto padrão; na tela, saldo com sinal
  ("+30 empregos"), "1 emprego" no singular e índices sem o "(média = 100)" repetido.

**Testes:** 633 na API e 40 na tela.

## 25. Transparência das contas e ranking de cidades (29/11/2026)

Uma revisão externa da resposta "Quais cidades do Nordeste oferecem mais oportunidades… em TI?"
apontou cinco problemas. Conferidos nos dados:
- **Formados por 100 empregos (42,8) "não bate" com 15.361 ÷ 38.245:** a conta usa os empregos do
  mesmo ano dos formados (2024: 35.884), o que está certo, mas não aparecia. Agora o nome traz o
  ano e o indicador mostra a conta.
- **Série de salários "até 2024, de R$ 7.130 a R$ 7.590":** a revisão leu as marcas do eixo do
  gráfico, não os dados (a série vai de R$ 7.431,75 em 2020 a R$ 7.456,53 em 2025, igual ao
  salário médio). A tela passou a listar os valores ano a ano.
- **Ganho real de 0,1% "incompatível":** com os valores reais, a taxa composta dá 0,07% ao ano;
  o erro veio da mesma leitura do eixo.
- **Média ou taxa composta?** Composta (CAGR); agora a conta diz.
- **A pergunta sobre cidades não foi respondida:** verdade. O sistema não ordenava cidades e
  respondeu pela região sem avisar.

**Decisões:**
- `Indicador.Calculo`: os indicadores com divisão ou taxa mostram a conta, com numerador,
  denominador e anos (`Calculos`), e a tela mostra em "Todos os números".
- **Ranking de cidades** ("quais cidades…", "onde tem mais…", reconhecido pelo código em
  `PedidoDeRanking`): as cidades da área ordenadas pelas contratações com carteira dos últimos
  12 meses (Novo CAGED já importado), com desligamentos e saldo. Numa cidade, vale o estado dela.
  Texto montado pelo código, sem IA. Cada cidade vira um botão para a análise completa, e o fluxo
  guiado ganhou o tema "Quais cidades mais contratam?".
- Limite: o ranking mede contratações (vagas preenchidas), não vagas abertas, e favorece cidades
  grandes; o aviso diz isso. Não há ranking pela RAIS (exigiria uma consulta por cidade).

**Testes:** 658 na API e 45 na tela.

## 26. Estabelecimentos do ramo: IBGE CEMPRE (29/11/2026)

O retorno do uso foi que as respostas de negócio pareciam de emprego. Era a fonte: para um setor, o
sistema só tinha empregos com carteira (RAIS/CAGED), população e PIB — nada sobre as empresas.

**Decisões:**
- **CEMPRE pela API do SIDRA, tabela 9528** (2022–2024, município, classe CNAE): unidades locais
  (estabelecimentos), pessoal ocupado total (inclui sócios e donos) e assalariados. Sem download, no
  mesmo cliente do SIDRA (`IFonteEstabelecimentos`), com cache de 90 dias. A categoria da classe vem
  dos metadados da tabela ("47.61-0" → id 117467). "-" é zero; "X" (sigilo) e ".." ficam de fora.
- Alternativas descartadas por ora: não há API oficial que conte empresas por CNAE e cidade (a base
  completa de CNPJs da Receita exige baixar vários GB; o Mapa de Empresas só exporta pelo painel).
- Para quem vende ao morador, a concorrência passa a ser **habitantes por estabelecimento** vs.
  Brasil (mesmos limites de antes); habitantes por emprego vira só informação, para não contar duas
  vezes. Sem CEMPRE, continua por emprego. Também entram, sem pontos, quantos estabelecimentos
  existem (e quantos eram em 2022) e o tamanho médio (pessoas por estabelecimento, com os donos).
- Nos motivos de negócio, estabelecimentos e concorrência vêm primeiro; o prompt pede a mesma ordem.
- Ex. real (livraria/papelaria em Picos): 23 estabelecimentos (22 em 2022), 2,3 pessoas por
  estabelecimento (Brasil 3,2), 3.749 habitantes por estabelecimento (Brasil 4.434, parecido). O
  veredito foi de −2 para −3: antes, habitantes por emprego dava +1 ("setor pequeno"), mas o número
  de lojas para a população é parecido com o do país.
- Limites: MEI sem empregados pode não aparecer no CEMPRE; os dados vão até 2024. A IA local ainda
  troca o sentido de frases (nesse exemplo, disse que a tendência era da cidade, e era do estado).

**Testes:** 666 na API e 45 na tela.

