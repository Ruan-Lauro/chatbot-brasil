# Estudo — "Vale a pena?": chatbot de mercado de trabalho com dados públicos

> Pesquisa feita em 26/11/2026. As APIs marcadas com ✅ foram testadas de verdade nesse dia.

## 1. A ideia em uma frase

Um chat em que o trabalhador (ou o futuro empreendedor) pergunta em português
comum — *"Vale a pena virar técnico de enfermagem em Juiz de Fora?"* — e recebe
uma resposta de economista: **tendência do emprego, salário, quanta gente está se
formando na área, tamanho do mercado local e um veredito claro**, sempre dizendo
de onde veio cada número e **admitindo quando não há dados suficientes**.

## 2. Já existe isso?

Existe muita coisa **parecida**, mas nada que junte as três pontas (emprego +
formação + mercado local) num veredito para o trabalhador comum.

| Solução | O que faz | O que falta para o seu caso |
|---|---|---|
| [Chatbot da Base dos Dados](https://basedosdados.org/blog/chatbot) | Chat que transforma pergunta em SQL sobre 740+ tabelas (RAIS, CAGED, CNPJ…) e mostra a consulta | Ferramenta para **analistas**: devolve números/tabelas, não um veredito "vale a pena". É o concorrente técnico mais próximo. |
| Alvo Certo (Google Cloud + Sebrae-SP, usa Gemini) | Indica regiões com potencial para abrir negócio, cruzando IBGE, Receita e Google Maps | Foco só em **empreendedor/ponto comercial**; não fala de carreira nem de formação. |
| [Radar Sebrae / DataSebrae / Mapeamento de Mercado (Sebrae-PR)](https://sebraepr.com.br/?p=407877) | Painéis de oportunidade, saturação e mortalidade de negócios | Painéis estáticos, regionais, sem conversa e sem ponte com o emprego. |
| [DataViva](https://dataviva.info) | Visualizações de RAIS, comércio exterior, complexidade econômica, educação | Excelente fonte, mas exige que o usuário saiba ler gráficos e códigos CNAE/CBO. Não dá opinião. |
| [PDET — Perfil do Município / Mapa do Emprego Formal](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/acoes-e-programas/programas-projetos-acoes-obras-e-atividades/estatisticas-trabalho/perfil-do-municipio) | Painéis oficiais de RAIS/CAGED por município | Linguagem técnica, sem cruzamento com educação. |
| [Mapa de demandas por EP (MEC)](https://www.gov.br/mec/pt-br/qualificamais/documentos/Metodologia_Mapa_de_demandas_por_EP_2.pdf) | Cruza demanda do mercado com oferta de cursos técnicos | Uso interno do governo, não é interativo para o cidadão. |
| Guias salariais (Catho, Glassdoor etc.) | Salário por cargo | Não mostram tendência nem saturação de formados. |

**Oportunidade (o seu diferencial):**
1. **Público leigo** — resposta em linguagem simples, com semáforo (🟢🟡🔴).
2. **Cruzamento** emprego × formação × população/PIB, que hoje vive em painéis separados.
3. **Honestidade sobre dados** — dizer "não tenho dados para isso" e oferecer a pergunta que *dá* para responder. Quase ninguém faz isso, e é o que evita a IA inventar números.
4. **Regras de análise auditáveis** — o veredito vem de regras de código (explicáveis), não da "opinião" do modelo. Isso é um ótimo argumento de portfólio.

## 3. Fontes de dados (o que testei)

| Fonte | Acesso | O que dá | Status |
|---|---|---|---|
| **DataViva+ API** — `api.dataviva.info` ([docs Swagger](https://api.dataviva.info/docs)) | REST, sem chave | RAIS por **família CBO** (ocupação) e **classe CNAE** (atividade), por localidade, **2006→2025**: vínculos e remuneração. Também: metadados de ocupação/CNAE/municípios, PIB, população, complexidade econômica, universidades e cursos superiores (rotas `/legado`) | ✅ Testado. Ex.: analistas de TI (CBO 2124) no Brasil: 449 mil vínculos (2023) → 472 mil (2024) → 491 mil (2025) |
| **SIDRA/IBGE** — `apisidra.ibge.gov.br` e `servicodados.ibge.gov.br/api/v3/agregados` ([docs](https://servicodados.ibge.gov.br/api/docs/agregados?versao=3)) | REST, sem chave | População estimada (tabela 6579), PIB municipal (5938), Censo 2022 (renda, escolaridade), IPCA (1737, para corrigir salários pela inflação), PNAD (desemprego por UF) | ✅ Testado. Ex.: população de São Paulo 2026 = 11.911.337 |
| **IBGE Localidades** ([docs](https://servicodados.ibge.gov.br/api/docs/localidades)) | REST | Nome da cidade → código IBGE de 7 dígitos (necessário para todo o resto) | ✅ |
| **BrasilAPI CNPJ** — `brasilapi.com.br/api/cnpj/v1/{cnpj}` | REST, sem chave | Situação cadastral, CNAE principal/secundários, município, porte, abertura | ✅ Testado |
| **Novo CAGED** ([microdados PDET](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/acoes-e-programas/programas-projetos-acoes-obras-e-atividades/estatisticas-trabalho/microdados-rais-e-caged)) | Arquivos .txt mensais (sem API oficial) | Admissões/demissões **do mês** por CBO e município — mostra o que está acontecendo *agora* (a RAIS tem atraso de ~1 ano) | Precisa pré-processar → fase 2 |
| **Censo da Educação Superior / INEP** ([dados abertos](https://www.gov.br/inep/pt-br/acesso-a-informacao/dados-abertos)) | Microdados CSV anuais | Cursos, matrículas, ingressantes e **concluintes** por curso, município e rede (pública/privada) | Precisa pré-processar → fase 1 |

**Riscos das fontes**
- A API do DataViva é a que alimenta o próprio site; não tem contrato público de estabilidade. → **cache obrigatório** e uma interface (`IFonteEmprego`) para poder trocar de fonte.
- A RAIS só cobre **emprego formal** (CLT/estatutário). Autônomos, MEI e informais ficam de fora — o bot precisa dizer isso.
- **Curso superior ≠ ocupação.** "Enfermagem" (curso) não é um código CBO. Vai precisar de uma tabela de-para curso→família CBO (começar manual com ~50 cursos mais procurados).
- Municípios pequenos têm números pequenos: 3 → 6 vagas é "+100%" mas não significa nada. As regras precisam de um **volume mínimo**.

## 4. Como a "lógica de economista" funciona

O segredo para não virar um chatbot que inventa coisas: **a IA não calcula nem opina sozinha.**

```
Pergunta  ──►  [1] IA entende a intenção e as entidades
                    (ocupação? cidade? CNPJ? período?)
                         │  usa ferramentas de busca de código
                         ▼
              [2] Resolver entidades  ── "técnico de enfermagem" → CBO 3222
                                         "Juiz de Fora"         → 3136702
                         ▼
              [3] Buscar dados (C#)  ── DataViva, SIDRA, INEP, BrasilAPI
                         ▼
              [4] Calcular indicadores (C#, determinístico)
                         ▼
              [5] Checar suficiência ── tem dados mínimos para esta pergunta?
                    │ não                         │ sim
                    ▼                             ▼
          resposta "sem dados" + modelo   [6] Regras → semáforo + nota de confiança
          de pergunta que dá para fazer          ▼
                                          [7] IA escreve a explicação em
                                              linguagem simples, citando só
                                              números vindos do passo 4
```

### Indicadores (todos calculados em código)

**Funil do trabalhador — "vale a pena entrar nessa área / nessa cidade?"**

| Indicador | Cálculo | Lê-se como |
|---|---|---|
| Tendência do emprego | Crescimento médio anual (CAGR) dos vínculos da família CBO, 5 anos, no local e no Brasil | "Está crescendo / estável / encolhendo" |
| Momento atual | Saldo do CAGED dos últimos 12 meses (fase 2) | "Está contratando agora?" |
| Salário real | Remuneração ÷ vínculos, corrigida pelo IPCA; comparada à média do município | "Paga acima ou abaixo da média local" |
| Concentração local (Quociente Locacional) | (emprego da ocupação na cidade ÷ emprego total na cidade) ÷ (mesma razão no Brasil) | > 1 = a cidade é "polo" dessa profissão |
| Pressão de formados | Concluintes anuais na área (região) ÷ vínculos existentes (ou ÷ novas vagas) | Alto = muita gente disputando |
| Oferta pública | Existe curso em IES pública na cidade/região? | "Dá para estudar de graça perto" |
| Contexto | População, crescimento populacional, PIB per capita | Tamanho do mercado |

**Funil do negócio — "vale a pena abrir/investir nesse tipo de negócio aqui?"**

| Indicador | Cálculo |
|---|---|
| Setor (via CNPJ ou descrição) | BrasilAPI → CNAE principal |
| Tendência do setor no município | Vínculos da classe CNAE ao longo do tempo (DataViva) |
| Habitantes por empresa/emprego do setor | População ÷ vínculos do CNAE (proxy de saturação) |
| Renda local | PIB per capita e renda do Censo 2022 (SIDRA) |
| Complexidade/vocação | Endpoints de complexidade e proximidade do DataViva |

> ⚠️ Atenção ao enquadramento: o bot deve analisar **o mercado/setor**, não dizer "compre/invista nesta empresa". Recomendar investimento em empresa específica é aconselhamento financeiro. Coloque o aviso "análise educativa de mercado, não é recomendação de investimento". E **não exiba os sócios (QSA)** que a BrasilAPI retorna — são dados pessoais (LGPD).

### Veredito por regras (exemplo inicial — ajustável)

```
Pontos = 0
Tendência local (CAGR 5a):   > +3% → +2 | 0..3% → +1 | < 0 → -2
Salário vs média local:      > 1,2x → +1 | < 0,8x → -1
Pressão de formados:         baixa → +1 | alta → -1
Quociente locacional:        > 1,2 → +1 (polo)  | < 0,5 → -1
Volume mínimo: se vínculos locais < 50 → confiança "baixa" e usa dados da UF

🟢 ≥ 3   "Boa aposta"   🟡 0..2  "Depende"   🔴 < 0  "Cuidado"
Confiança = % dos indicadores que tinham dados
```

### Quando não há dados

Cada ferramenta devolve `{ status: ok | parcial | sem_dado, cobertura, motivo }`.
Cada tipo de pergunta tem requisitos mínimos (ex.: "tendência de carreira" exige
pelo menos a série RAIS). Se faltar, a resposta segue um modelo fixo:

> Não tenho dados suficientes para responder **qual o salário de motorista de
> aplicativo em Ouro Preto** — essa ocupação é informal e não aparece na RAIS.
>
> O que eu consigo te mostrar:
> - Emprego formal de **motoristas de carro (CBO 7823)** em Ouro Preto e em MG
> - População e renda de Ouro Preto
>
> Experimente perguntar assim:
> *"Como está o emprego de **[ocupação]** em **[cidade]** nos últimos **[5]** anos?"*

## 5. Arquitetura proposta (no seu projeto .NET 10 atual)

Seu projeto já é uma Web API ASP.NET Core — ótimo, e encaixa bem em POO:

```
chatbot/
├─ Controllers/
│  └─ ChatController.cs          POST /api/chat  (pergunta → resposta + dados + fontes)
├─ Ia/
│  ├─ ClaudeOrquestrador.cs      loop de "tool use": IA pede ferramenta → C# executa → devolve
│  └─ Ferramentas/               cada ferramenta = 1 classe que implementa IFerramenta
│     ├─ BuscarOcupacao.cs       nome → CBO (metadados DataViva)
│     ├─ BuscarMunicipio.cs      nome → código IBGE
│     ├─ AnalisarCarreira.cs     roda o funil do trabalhador
│     └─ AnalisarSetor.cs        roda o funil do negócio (CNPJ/CNAE)
├─ Fontes/                       um cliente HTTP por fonte, atrás de interfaces
│  ├─ IFonteEmprego.cs  → DataVivaClient.cs
│  ├─ IFonteDemografia.cs → SidraClient.cs
│  ├─ IFonteEmpresa.cs  → BrasilApiClient.cs
│  └─ IFonteEducacao.cs → InepRepositorio.cs (SQLite gerado dos microdados)
├─ Dominio/
│  ├─ SerieTemporal.cs, Indicador.cs, Veredito.cs, Confianca.cs
│  ├─ CalculadoraIndicadores.cs  CAGR, QL, deflação IPCA…
│  └─ Avaliadores/               IAvaliador → AvaliadorCarreira, AvaliadorSetor
└─ wwwroot/                      página de chat simples (HTML/JS + gráfico)
```

**Pontos de POO para mostrar no portfólio:** interfaces para fontes (trocar DataViva
por Base dos Dados sem mexer no resto), padrão *Strategy* nos avaliadores, objetos
de valor (`SerieTemporal`, `Veredito`), injeção de dependência, `HttpClientFactory`
+ cache (`IMemoryCache`/SQLite), testes unitários nas regras de veredito.

**IA:** API da Anthropic com *tool use* (o modelo recebe a lista de ferramentas
acima e decide quais chamar). Para custo baixo dá para usar o Claude Haiku 5.5 no
roteamento e o Sonnet 5.5 na redação final. Regra no prompt de sistema: *"só cite
números que vieram das ferramentas; se uma ferramenta devolver `sem_dado`, use o
modelo de resposta de falta de dados"*.

## 6. Plano de implementação em fases

| Fase | Entrega | Resultado visível |
|---|---|---|
| **0 — Esqueleto** | `SidraClient`, `DataVivaClient`, resolução de município/ocupação, endpoint `/api/chat` sem IA (parâmetros fixos) | `GET` que devolve série de emprego + população de uma cidade |
| **1 — Cérebro** | Calculadora de indicadores, `AvaliadorCarreira`, veredito, testes unitários | Veredito 🟢🟡🔴 calculado e testado |
| **2 — IA** | Orquestrador com tool use, prompt de sistema, resposta "sem dados" | Chat respondendo perguntas livres |
| **3 — Educação** | Script que baixa microdados do INEP → SQLite; tabela curso→CBO | "Muita gente se formando?" e "tem universidade pública?" |
| **4 — Negócio** | `BrasilApiClient`, `AvaliadorSetor` | Pergunta com CNPJ ou tipo de negócio |
| **5 — Agora** | CAGED mensal pré-processado | "Está contratando nos últimos 12 meses?" |
| **6 — Vitrine** | Front com gráficos, conjunto de ~30 perguntas de teste (avaliação), deploy | Link para o portfólio |

## 7. Próximo passo sugerido

Começar pela **Fase 0 + 1**: é onde está a parte de engenharia/POO mais
interessante e dá para testar sem gastar nada com IA. Com o veredito funcionando
para "ocupação + cidade", plugar a IA na Fase 2 é rápido.
