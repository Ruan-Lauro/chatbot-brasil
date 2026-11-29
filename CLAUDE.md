# Vale a pena? — chatbot de mercado de trabalho

Agente de IA (.NET 10, ASP.NET Core Web API) que busca dados públicos (DataViva/RAIS,
SIDRA/IBGE) e traduz para linguagem simples: se uma profissão, cidade ou setor
"vale a pena". Projeto de portfólio (curso de POO, Senac). Documentação em docs/:
ARQUITETURA.md (camadas, padrões, diagramas), FASES.md (roteiro, dados e lógica),
DECISOES.md (histórico de decisões e registro de cada fase), ESTUDO.md (pesquisa).

## Comandos
- Banco: `docker compose up -d` (PostgreSQL na porta **5433**; a 5432 é do Postgres instalado no Windows)
- API: `dotnet run --project src/Chatbot.Api --launch-profile http` → http://localhost:5029
- Tela (React + TS + Tailwind, pasta `web/`): `npm run build` gera no `wwwroot` da API (não versionado);
  `npm run dev` → http://localhost:5173 com proxy de `/api` para 5029; testes com `npm test` (Vitest)
  (Swagger para testar em `/swagger`, alternativa em `/scalar`; na 1ª execução aplica migrations e carrega municípios/ocupações)
- Testes: `dotnet test` (pare a API antes: o executável em uso trava o build) e `npm test` em `web/`
- Importar o Censo da Educação Superior (INEP): `dotnet run --project src/Chatbot.Api -- importar-inep <zip>`
  (zip dos microdados do site do INEP; importa em ~16 s e substitui o ano; hoje há 2019–2024)
- Importar o Novo CAGED: `dotnet run --project src/Chatbot.Api -- importar-caged <pasta com os .7z>`
  (CAGEDMOV/FOR/EXC do FTP do PDET; hoje há out/2025–set/2026 em `..\dados\caged`, ~4 min)
- Avaliar o chat com a IA real (30 perguntas, ~30 min com Ollama): `dotnet run --project src/Chatbot.Api --no-build --
  avaliar-chat <raiz>\avaliacao\perguntas.json <raiz>\docs\AVALIACAO.md`
  (o `dotnet run` troca a pasta atual para o projeto: use caminhos absolutos)
- Imagem de produção: `docker build -t vale-a-pena .` (porta 8080; configuração por variáveis de ambiente)
- Nova migration: `dotnet ef migrations add <Nome> --project src/Chatbot.Api --output-dir Data/Migrations`

## Particularidades das fontes
- DataViva usa o código de município com **6 dígitos** (IBGE sem dígito verificador): `Municipio.CodigoDataViva`.
- `raisEvolucao` responde em Server-Sent Events (`data: {...}` por ano); `remun / vinc` = salário médio mensal.
- População do SIDRA (tabela 6579) não tem 2022–2023 (ano do Censo); o CAGR usa a distância real em anos.
- RAIS por família CBO (4 dígitos), não por ocupação (6 dígitos).
- Estado no DataViva: `nivel=estado&loc=31` (código IBGE da UF). Região: `nivel=regiao&loc=2` (1 Norte … 5 Centro-Oeste).
  Brasil: `nivel=regiao` sem `loc` (soma das 5 regiões).
- A análise vale para cidade, estado, região ou Brasil (`Localidade` + `Geografia`). Pergunta sem lugar → Brasil
  inteiro, com aviso; nunca exigir cidade. O lugar é decidido pelo código no `AgenteChat`, não pela IA.
- IPCA: SIDRA tabela 1737, variável 2266, mensal; usamos a média anual só de anos com 12 meses.
- INEP: CSV em Latin-1 com ";" e campos entre aspas; código do curso é CINE (`0913E01` = Enfermagem).
  De-para curso → família CBO em `CursosDaOcupacao` (um curso por família; 4 dígitos = prefixo).
  Concorrência de formados é comparada com o Brasil na mesma profissão, nunca por limite fixo.
  A CINE mudou em 2024 (cursos de computação): anos antigos são gravados com o código atual
  (`CursosDaOcupacao.CodigoAtual`). A evolução dos formados é informativa, sem pontos.
- Regras do veredito ficam em `RegrasCarreira` e `RegrasSetor` (Services/Analise); as tabelas de pontos estão em docs/FASES.md.
- Setor = classe CNAE de 5 dígitos (DataViva `cnae=47211&group_by=cnae`); o CNPJ traz a subclasse de 7.
  Nomes populares ("farmácia") ficam em `NomesDeNegocio`; a CNAE oficial não usa essas palavras.
- PIB do SIDRA (tabela 5938, variável 37) vem em mil reais e vai até 2023.
- CEMPRE do SIDRA (tabela 9528, 2022–2024, classificação 12762): estabelecimentos (706), pessoal
  ocupado com donos (707) e assalariados (708) por classe CNAE e município. A categoria da classe vem
  dos metadados ("47.61-0" → id). No negócio, a concorrência é habitantes por estabelecimento.
- BrasilAPI: 404/400 = CNPJ não encontrado (SemDado); 429 = limite de pedidos. Nunca ler/exibir `qsa`.
- Nomes populares de profissão ("desenvolvedor" → 2124, não 3171) ficam em `NomesDeProfissao`,
  consultados antes do catálogo CBO.
- Anos citados ("de 2020 a 2026", "desde 2018") são lidos por `Periodo.NaPergunta` (código, não IA);
  `AnaliseQuery.Desde/Ate` recortam a série até o último dado e avisam quando o pedido passa dele.
- CAGED: UTF-8 com ";", município de 6 dígitos (999999 = sem município), códigos sem zero à
  esquerda (CBO "10105", subclasse "151201"). FOR soma no mês da movimentação, EXC desconta.
  Não conta estatutários. O saldo de 12 meses (`MomentoAtual`) é informativo, sem pontos.
- Séries com salto num único ano (`SerieTemporal.DetectarSalto`) pontuam pela mediana das variações
  anuais, não pelo CAGR; sempre testar regra nova com séries reais (ver caso de Picos em docs/FASES.md).

## Regras de domínio (não negociáveis)
- **A IA nunca calcula nem inventa números.** Indicadores e veredito são calculados em C#
  (`Models`/`Services`); a IA só escolhe ferramentas e redige a explicação.
- Falta de dados **não é erro**: responder `200` com `dadosSuficientes: false` + `SugestaoDto`
  (o que falta, o que existe, modelo de pergunta).
- Toda resposta cita as fontes (`FonteDto`) e avisa que a RAIS cobre só emprego formal.
- Análise de CNPJ é sobre o **setor/mercado**, nunca "invista nesta empresa".
  Não exibir sócios (QSA), por causa da LGPD.

## Arquitetura
- Pastas: `Controllers → Services → (Models, Integrations, Data)`; `Agent/` usa os mesmos Services.
  `Models` não depende de HTTP nem de banco.
- DTOs são `record` em `DTOs/Requests` e `DTOs/Responses`; Entities (EF Core) ficam em `Data/Entities`.
- Cada fonte externa fica atrás de uma interface (`IFonteEmprego`, `IFonteDemografia`…).
  O cache é um Decorator (memória → PostgreSQL → API) e o cliente HTTP não sabe que há cache.
- PostgreSQL via EF Core + Npgsql. Busca de nomes: texto normalizado (sem acento) + todas as palavras contidas.
- Serviços devolvem `ResultadoServico<T>` (Ok / NaoEncontrado → 404 / Indisponivel → 503); erros em ProblemDetails.
- IA atrás de `IModeloLinguagem`. Provedor em `Ia:Provedor`: `Ollama` (local, padrão, modelo em
  `Ia:ModeloOllama`) ou `Anthropic` (SDK oficial `Anthropic`, modelo em `Ia:ModeloAnthropic`,
  chave em user-secrets `Ia:ChaveAnthropic` ou `ANTHROPIC_API_KEY`).
  **A chave ainda não foi enviada**: o provedor Anthropic só foi testado com fixture, nunca com a IA real.
- O modelo de IA é embrulhado por `ModeloComTetoDeGasto` (Decorator): grava tokens e custo em `uso_ia`
  e para no teto `Ia:TetoDiarioUsd`. Preços em `PrecosIa` (IA local = 0).
- Fluxo fixo em 2 chamadas: extrair JSON validado por esquema → C# calcula → IA redige.
  Avisos obrigatórios são colados pelo código; números do texto da IA são conferidos.
- Agente em `Agent/`: `AgenteChat` orquestra; prompts em `Agent/Prompts/*.md` (recurso embutido).
  Erros reais da IA viram casos de teste em `tests/Chatbot.Tests/Agent/AgenteChatTests.cs`.
- A primeira frase do texto tem que concordar com o veredito: os fatos trazem "Comece com" e o
  código descarta o texto com a marca de outro veredito na abertura.
- Para testar o chat de verdade o Ollama precisa estar aberto com `qwen3.5:4b`; leva ~45 s por pergunta.
- Exemplos dentro dos prompts induzem a IA (ex.: "enfermeira → Enfermeiro" fez trocar a profissão):
  evitar exemplos que se pareçam com perguntas reais.
- Chaves de API ficam em `user-secrets`, nunca no Git.

## Tela (web/)
- Roteiro da conversa em `web/src/conversa/fluxo.ts` (funções puras, testadas em `fluxo.test.ts`).
- Cada pergunta vai com `ContextoConversa` (entendimento da resposta anterior); o `AgenteChat`
  completa com ele o que a pergunta nova não disser. A cidade da IA só vale se estiver na pergunta nova.
- Sugestões prontas usam códigos conferidos no catálogo (CBO/CNAE); textos da API nunca como HTML.

## Como trabalhar
- **TDD**: escrever o teste primeiro (xUnit + NSubstitute), depois o código.
- Testes nunca chamam a internet nem a IA real: usar JSON salvos em `tests/Chatbot.Tests/Fixtures`.
- Rodar os testes: `dotnet test`
- Código e nomes de domínio em português (`Municipio`, `SerieTemporal`, `Veredito`);
  termos técnicos de .NET ficam em inglês (`Controller`, `Service`, `Repository`).
