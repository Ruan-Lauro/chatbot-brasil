# Fases do projeto — dados e lógica

> O roteiro do "Vale a pena?": o que cada fase entrega, que dados usa e qual raciocínio
> segue. Como o código está organizado fica em [ARQUITETURA.md](ARQUITETURA.md).
> Atualizado em 26/11/2026.

## A ideia

Um chat em que a pessoa pergunta em português comum, por exemplo *"Vale a pena ser
técnico de enfermagem em Juiz de Fora?"*, e recebe a resposta de um economista: se o
emprego está crescendo, se paga bem, se a cidade é forte na área e, no fim, um
veredito simples (🟢 Boa aposta, 🟡 Depende ou 🔴 Cuidado), sempre dizendo de onde vêm os
números e admitindo quando não há dados suficientes.

## Situação de cada fase

| Fase | Nome | Entrega | Situação |
|---|---|---|---|
| 0 | Base | Dados públicos chegando, com cache e busca por nome | ✅ Concluída |
| 1 | Cérebro | Veredito calculado por regras, sem IA | ✅ Concluída |
| 2 | Agente | Chat: a IA entende a pergunta e explica o veredito | ✅ Concluída (IA local) |
| 2b | Agente na nuvem | Mesmo chat com a API da Anthropic, para a versão pública | 🟡 Implementada, com teto de gasto (Fase 6); **sem chave da API enviada**, então não testada com a IA real |
| 3 | Educação | Quantas pessoas se formam na área (concorrência) e onde estudar de graça | ✅ Concluída (Censos Superiores 2019–2024) |
| 4 | Negócio | Análise de setor e de CNPJ ("vale a pena abrir aqui?") | ✅ Concluída |
| 5 | Agora | Contratações e demissões dos últimos 12 meses | ✅ Concluída (CAGED out/2025 a set/2026, sem pontos) |
| 6 | Vitrine | Tela com gráficos, avaliação da IA e publicação | 🟡 Tela, proteções, avaliação, CI e Docker prontos; falta publicar |

```mermaid
flowchart LR
    F0["0 · Base<br/>dados + cache"] --> F1["1 · Cérebro<br/>veredito"]
    F1 --> F2["2 · Agente<br/>chat com IA"]
    F2 --> F3["3 · Educação<br/>formados"]
    F2 --> F4["4 · Negócio<br/>setor e CNPJ"]
    F2 --> F5["5 · Agora<br/>CAGED"]
    F3 --> F6["6 · Vitrine<br/>front + deploy"]
    F4 --> F6
    F5 --> F6
    classDef pronta fill:#d4edda,stroke:#2e7d32,color:#1b3a1e
    class F0,F1,F2,F3,F4,F5 pronta
```

As fases 3, 4 e 5 não dependem umas das outras: cada uma só adiciona uma fonte e um
indicador novos, sem mexer no resto.

---

## Os dados

| Fonte | O que traz | Como acessamos | Usada na fase |
|---|---|---|---|
| **RAIS** (Ministério do Trabalho), via **DataViva** | Empregos formais e salário médio, por ocupação (CBO) e por setor (CNAE), de 2006 a 2025, por município, estado e Brasil | API `api.dataviva.info` | 0, 1, 4 |
| **IBGE – SIDRA** | População estimada (tabela 6579, cidade a Brasil), IPCA (tabela 1737) e PIB (tabela 5938, até 2023) | API `servicodados.ibge.gov.br` | 0, 1, 4 |
| **IBGE – Localidades** | Lista oficial dos 5.571 municípios, com o código de 7 dígitos | API, carregada uma vez no banco | 0 |
| **Catálogo CBO** (via DataViva) | 2.694 ocupações e suas 624 famílias | API, carregado uma vez no banco | 0 |
| **INEP – Censo da Educação Superior** | Cursos, matrículas e concluintes por curso, cidade e rede (pública/privada) | Zip anual (2019: 17 MB … 2024: 457 MB), importado com `importar-inep` | 3 |
| **IBGE – CEMPRE** (tabela 9528) | Estabelecimentos, pessoal ocupado (com donos) e assalariados por classe CNAE e município, 2022–2024 | API `servicodados.ibge.gov.br` | 6 |
| **BrasilAPI – CNPJ** | Situação da empresa, atividade principal (CNAE), cidade e porte (os sócios são descartados) | API `brasilapi.com.br` | 4 |
| **Catálogo CNAE** (via DataViva) | 670 classes e 1.300 subclasses de atividade econômica | API, carregado uma vez no banco | 4 |
| **Novo CAGED** | Admissões e desligamentos de cada mês, por ocupação (CBO) e setor (CNAE), por cidade | Arquivos `.7z` mensais do FTP do PDET (~50 MB cada), importados com `importar-caged` | 5 |

**Limites que o chat sempre deixa claros:**
- A RAIS conta **só emprego formal** (carteira assinada e servidores). Autônomos, MEI e
  informais não aparecem.
- A RAIS chega com cerca de 1 ano de atraso. O CAGED (fase 5) cobre o período recente.
- Os dados são por **família** de ocupação. "Técnico de enfermagem" e "Auxiliar de
  enfermagem" estão juntos na família 3222.

---

## Princípios da lógica

1. **A IA não calcula nem inventa números.** Todo indicador e todo veredito saem de
   código C# testado. A IA só entende a pergunta e explica o resultado.
2. **Falta de dado não é erro.** O chat diz o que não sabe, mostra o que tem e sugere
   uma pergunta que dá para responder.
3. **Sempre comparar.** Um número sozinho não diz nada: a cidade é comparada com o
   estado e com o Brasil, e o salário com a média da própria cidade.
4. **Desconfiar de números pequenos.** Uma cidade com 5 vagas que vira 6 "cresceu 20%".
   Abaixo de 50 empregos, a tendência usada é a do estado e a confiança cai.
5. **Dinheiro de anos diferentes não se compara direto.** Salários são corrigidos pela
   inflação (IPCA) antes de medir se subiram ou caíram.
6. **Cada ponto tem uma frase.** Toda regra que soma ou tira pontos gera um motivo
   legível. O usuário vê por que o veredito saiu daquele jeito.

---

## Fase 0 — Base ✅

**Objetivo:** fazer os dados públicos chegarem de forma confiável e rápida.

**Lógica:**
- **Nome → código.** As APIs só aceitam códigos (município de 7 dígitos, CBO de 4). Os
  catálogos ficam no PostgreSQL, e a busca tira acentos e exige que todas as palavras
  apareçam: "tecnico enfermagem" encontra "Técnico de enfermagem" (CBO 3222).
- **Cache em duas camadas:** memória, depois PostgreSQL, depois a API. A RAIS fica 30
  dias no cache e a população, 90. Se a fonte cair, usamos o cache vencido em vez de
  mostrar erro.
- **Crescimento anual (CAGR):** considera a distância real entre os anos, porque a série
  de população do IBGE não tem 2022 e 2023 (anos do Censo).

**Resultado:** 1ª consulta ~1,7 s, repetida ~9 ms. Endpoints de busca, perfil do
município e série de emprego.

---

## Fase 1 — Cérebro (veredito) ✅

**Objetivo:** responder "vale a pena?" com regras de economista, explicáveis e testadas.

**Dados usados em cada análise:** emprego e salário da ocupação **na cidade**, **no
estado** e **no Brasil**; total de empregos da cidade e do Brasil; IPCA. Só a série da
cidade é obrigatória. Se outra fonte faltar, o indicador fica "sem dado" e a confiança cai.

### Indicadores que valem pontos

| Indicador | Pergunta que responde | Cálculo | Pontos |
|---|---|---|---|
| **Tendência do emprego** | Está abrindo ou fechando vaga? | Crescimento médio anual (CAGR) dos empregos no período | > 3,0%/ano: **+2** · 0 a 3,0%: **+1** · negativo: **−2** |
| **Salário vs. cidade** | Paga melhor que a média local? | Salário médio da ocupação ÷ salário médio de todos os empregos da cidade × 100 | ≥ 120: **+1** · < 80: **−1** |
| **Ganho real** | O salário está subindo mais que a inflação? | CAGR do salário já corrigido pelo IPCA | > 1,0%/ano: **+1** · < −1,0%/ano: **−1** |
| **Concentração** (quociente locacional) | A cidade é forte nessa profissão? | (ocupação ÷ total na cidade) ÷ (ocupação ÷ total no Brasil) | ≥ 1,2: **+1** · < 0,5: **−1** |

Uma regra extra, que veio dos dados reais: **ser polo de uma profissão que está
encolhendo não soma ponto.** Telemarketing em São Paulo é 2× mais concentrado que no
Brasil, mas perde 10,9% dos empregos por ano. Mais concentração ali significa mais gente
disputando as vagas que restam.

### Salto em um único ano (regra adicionada depois do caso de Picos)

O CAGR só olha o primeiro e o último ano. Se o emprego ficou parado por anos e explodiu
no fim, ele mostra um crescimento "anual" que nunca aconteceu. Caso real, técnicos de
enfermagem em Picos (PI):

| 2020 | 2021 | 2022 | 2023 | 2024 | 2025 |
|---|---|---|---|---|---|
| 199 | 220 | 232 | 231 | 321 | **709** (+121% num ano) |

O CAGR dá **+28,9% ao ano**, mas o ritmo típico é **~10,6%**. O salário teve o mesmo
padrão em 2023 (+30% acima da inflação num ano, provavelmente o piso nacional da enfermagem).

**Regra:** é um *salto* quando um único ano

- varia pelo menos **40%** (emprego) ou **20%** (salário real), para cima ou para baixo, e
- explica **mais da metade** da variação do período (medida em logaritmo, em que as
  variações dos anos somam a do período).

Quando há salto:
1. O número do período continua visível, mas os **pontos usam o ritmo típico**, que é a
   mediana das variações anuais (um ano fora da curva não a mexe).
2. O motivo explica: *"Mas quase todo esse crescimento veio de 2025 (+120,9% em um ano),
   o que pode ser algo pontual, como uma contratação em massa; no ritmo típico dos anos, a
   variação é de 10,6% ao ano."*
3. A **confiança cai para no máximo média**.

Com a regra, Picos continua 🟢, porque mesmo o ritmo típico é forte, mas com confiança
**média** e os dois alertas. Os outros cinco exemplos abaixo não mudaram (nenhum alarme falso).

### Do total de pontos ao veredito

| Pontos | Veredito |
|---|---|
| 3 a 6 | 🟢 **Boa aposta** |
| 0 a 2 | 🟡 **Depende** |
| negativo | 🔴 **Cuidado** |

| Confiança | Quando |
|---|---|
| **Alta** | Todos os indicadores que se aplicam tinham dados (3 no Brasil inteiro; 4, ou 5 com a formação, nos outros lugares) |
| **Média** | Faltou algum indicador que se aplicava |
| **Baixa** | Menos de 50 empregos na cidade, só 1 indicador, ou série com menos de 3 anos |

Um salto em um único ano limita a confiança a **média**.

As regras comparam o valor **arredondado que o usuário vê**. Se a tela mostra "3,0%", a
regra também usa 3,0, e o texto nunca contradiz a pontuação. Os limites ficam em
`RegrasCarreira` e podem ser ajustados no `appsettings.json`.

### Exemplos reais (RAIS 2020–2025)

| Pergunta | Veredito | Por quê |
|---|---|---|
| Técnico de enfermagem em Picos (PI) | 🟢 5 pts · **média** | +28,9%/ano, mas com salto em 2025 (ritmo típico 10,6%) · salário com salto em 2023 · polo (1,6×) |
| Técnico de enfermagem em Juiz de Fora | 🟢 4 pts · alta | +4,9%/ano · salário 12,6% acima da média · +2,0%/ano acima da inflação · polo (1,6×) |
| Analista de TI em São Paulo | 🟢 5 pts · alta | +8,0%/ano · salário R$ 10.979 · polo (3,1×) |
| Analista de TI em Serra do Salitre (MG) | 🟡 2 pts · **baixa** | Só 5 empregos: usa a tendência de MG (+6,9%) · profissão rara na cidade |
| Operador de caixa em Belo Horizonte | 🟡 0 pts · alta | +1,0%/ano (Brasil: 3,3%) · salário 53,5% abaixo da média |
| Telemarketing em São Paulo | 🔴 −2 pts · alta | −10,9%/ano · salário 62,9% abaixo da média |

---

## Fase 2 — Agente (chat com IA) ✅

**Objetivo:** a pessoa escreve a pergunta como quiser e recebe a análise explicada em
linguagem simples.

**IA:** local, com Ollama (`qwen3.5:4b`, raciocínio desligado), de graça para
desenvolver. Para a versão pública, a mesma interface troca para a API da Anthropic só
na configuração.

**Lógica: um fluxo fixo em 2 chamadas, e não um agente livre** (modelos pequenos erram
quando decidem sozinhos várias etapas):

```mermaid
flowchart LR
    P["Pergunta<br/>em texto livre"] --> E["IA · chamada 1<br/>extrair JSON<br/>(intenção, ocupação,<br/>cidade, anos)"]
    E --> R["C# · busca no banco<br/>nome → códigos"]
    R --> A["C# · Fase 1<br/>indicadores + veredito"]
    A --> D["IA · chamada 2<br/>redigir a explicação"]
    D --> V["C# · confere os números<br/>e cola os avisos"]
    V --> S["Resposta"]
    R -. "não achou / fora do escopo" .-> SD["Resposta 'sem dados'<br/>+ modelo de pergunta"]
```

**O que a IA faz e o que o código confere:**

| Etapa | Quem faz | Proteção no código |
|---|---|---|
| Entender a pergunta | IA (chamada 1), com JSON de formato obrigatório | Limpa os campos; se a IA esquecer o período ("últimos 10 anos"), o código lê da própria pergunta; limita a 2–15 anos |
| Achar a profissão | Código, no catálogo CBO | Nome escrito na pergunta tem prioridade sobre o palpite da IA; se nenhum nome da IA existir, procura as palavras da pergunta ("telemarketing") |
| Achar a cidade | Código, na lista do IBGE | A UF só é obrigatória se a pessoa a escreveu; cidade com o mesmo nome em vários estados → pergunta qual |
| Calcular o veredito | Código (Fase 1) | Mesma lógica do `GET /analise` |
| Explicar | IA (chamada 2) | Todo número do texto tem que existir nos fatos; senão, entra o texto padrão (veredito + motivos) |
| Avisos | Código | "Só emprego formal", "não é recomendação" e "confiança baixa" são colados pelo código |

Respostas de "não sei" (fora do tema, sem cidade, sem profissão, cidade não encontrada,
pergunta sobre negócio) são montadas pelo código, **sem gastar a segunda chamada da IA**.
Se a IA cair na redação, a resposta sai com o texto padrão; se cair na extração, o
chat responde 503 e sugere o `GET /analise`.

**Proteções de uso:** limite de 30 perguntas por hora por IP (`Chat:PerguntasPorHora`) e
prompts versionados em `Agent/Prompts/*.md`.

### Resultados reais (IA local, notebook sem GPU)

| Pergunta | Entendeu | Resposta | Tempo |
|---|---|---|---|
| "Vale a pena ser técnico de enfermagem em Juiz de Fora?" | 3222 · Juiz de Fora · 5 anos | 🟢 Texto da IA com 1,6×, 12,6%, 2,0% e 4,9% vs. 5,3% (todos conferidos) | ~50 s |
| "moço do caixa … em BH … últimos 10 anos" | 4211 · Belo Horizonte · **10 anos** | 🔴 "diminuindo 0,8% ao ano, enquanto no Brasil crescem 1,5%" | ~45 s |
| "Compensa trabalhar com telemarketing em São Paulo?" | 4223 (pelas palavras da pergunta) | 🔴 "caindo 10,9% ao ano", salário 62,9% abaixo da média | ~43 s |
| "Vale a pena ser analista de TI em Serra do Salitre?" | 2124 · Serra do Salitre (MG) | 🟡 confiança baixa + aviso colado pelo código | ~45 s |
| "Qual a melhor receita de bolo de cenoura?" | fora do tema | Explica o que o chat sabe fazer | ~14 s |
| "Vale a pena ser pedreiro?" | sem cidade | Pergunta a cidade | ~16 s |

### O que os testes com a IA real ensinaram

- **O exemplo do prompt induz a IA.** "enfermeira → Enfermeiro" no prompt fez a IA trocar
  "técnico de enfermagem" por "enfermeiro". O prompt agora manda manter a profissão como
  a pessoa escreveu, e o código dá prioridade ao nome que aparece na pergunta.
- **Comparação curta é lida ao contrário.** "(abaixo do Brasil: 7,7%)" virou "cresce mais
  rápido que o Brasil" no texto. Os motivos passaram a ser escritos por extenso ("menos
  que a média do Brasil (7,7% ao ano)").
- **Sem números, o validador não tem o que conferir.** O prompt passou a exigir que a IA
  cite números dos motivos; com isso, os textos ficaram mais exatos.
- **A IA chuta a UF.** "Serra do Salitre" veio como DF. O palpite só vale se a pessoa
  escreveu a sigla.

**Limite conhecido:** afirmações sem número (ex.: "o mercado é estável") não são
verificáveis automaticamente. Por isso a resposta da API sempre traz também o veredito e
os motivos estruturados, gerados pelo código.

**Ajuste depois do caso de Picos:** a "parte dos empregos da cidade" (ex.: 3,5%) saiu dos
fatos enviados à IA, porque ela a leu como "mercado pequeno" quando era 1,6× a proporção do
Brasil. E o prompt não pede mais "um ponto de atenção" a qualquer custo: só termina com um
alerta se algum motivo trouxer um.

---

## Fase 2b — Agente na nuvem (Anthropic) ✅ implementada, falta testar com chave

**Objetivo:** o mesmo chat, com uma IA mais rápida e precisa para a versão pública.

**O que foi feito:**
- `AnthropicModeloLinguagem`, segunda implementação de `IModeloLinguagem`, com o SDK
  oficial `Anthropic` (NuGet). A troca é só configuração: `"Ia:Provedor": "Anthropic"`.
- Modelo padrão `claude-opus-5-5` (`Ia:ModeloAnthropic`); para custo menor, `claude-haiku-5-5`.
- Esforço de raciocínio **baixo** (as duas tarefas são simples), JSON de formato
  obrigatório na extração e **fallback de recusa no servidor** (se o modelo recusar por
  política de segurança, a API refaz a chamada em outro modelo).
- Chave guardada fora do Git, em `user-secrets` (`Ia:ChaveAnthropic`) ou na variável
  `ANTHROPIC_API_KEY`.
- Tokens de cada chamada registrados no log.

**Para ligar** (com o terminal na pasta do projeto):

```powershell
dotnet user-secrets set "Ia:ChaveAnthropic" "sk-ant-..." --project src/Chatbot.Api
```

```powershell
dotnet user-secrets set "Ia:Provedor" "Anthropic" --project src/Chatbot.Api
```

> ⚠️ **Aviso: a chave da API da Anthropic não foi enviada.** O dono do projeto ainda não
> configurou `Ia:ChaveAnthropic` (nem `ANTHROPIC_API_KEY`). Por isso o provedor Anthropic
> só foi testado com respostas gravadas (`anthropic_resposta.json`), **nunca com a IA real**.
> O projeto continua usando a IA local (Ollama), que é o padrão. Se alguém ligar
> `"Ia:Provedor": "Anthropic"` sem chave, a API registra um aviso ao iniciar e o chat
> responde "IA indisponível" com o texto padrão calculado pelo código.

**Ainda falta:** teste real com uma chave. O teto diário de gasto foi feito na Fase 6.

---

## Fase 3 — Educação ✅

**Pergunta nova:** "Tem muita gente se formando nisso? Dá para estudar de graça perto?"

**Dados:** microdados do **Censo da Educação Superior 2024** (INEP), um zip de 457 MB com
uma linha por curso e município (720 mil linhas; os cursos a distância vêm separados por
polo). O comando `importar-inep` lê o zip e guarda só os totais no PostgreSQL.

> O DataViva também tem dados de ensino superior, mas só de 2009 a 2014, velhos demais
> para medir a concorrência de hoje.

**De-para curso → ocupação** (`CursosDaOcupacao`), feito à mão para 57 famílias CBO de
nível superior. Exemplos: Enfermagem → enfermeiros (2235); Direito → advogados (2410);
Ciência da computação, Sistemas de informação e mais 8 cursos → analistas de TI (2124);
todas as licenciaturas → professores do ensino médio (2321). Cada curso fica numa família
só, para não contar os mesmos formados duas vezes.

**Indicador 5 — concorrência de recém-formados:**

> formados por ano no estado ÷ empregos formais da área no estado × 100

| Comparado com o Brasil (mesma profissão) | Pontos |
|---|---|
| 1,5× ou mais | −1 (muita concorrência) |
| entre 0,67× e 1,5× | 0 (na média do país) |
| 0,67× ou menos | +1 (pouca concorrência) |

**Por que comparar com o Brasil, e não usar um limite fixo:** a razão muda muito entre
profissões, porque a RAIS só conta emprego com carteira. No Brasil, em 2024:

| Profissão | Formados por 100 empregos formais |
|---|---|
| Pedagogia (professores do fundamental) | 9,4 |
| Enfermagem | 11,7 |
| Medicina (médicos clínicos) | 15,8 |
| Computação (analistas de TI) | 20,3 |
| Psicologia | 49,0 |
| Direito | 76,7 |
| Arquitetura | 77,2 |

Advogados, psicólogos e arquitetos trabalham muito como autônomos. Um limite fixo daria
"muita concorrência" para essas profissões em qualquer lugar. Comparar o estado com o
Brasil na mesma profissão neutraliza isso. Quando o próprio Brasil passa de 50 formados
por 100 empregos, a frase ganha um alerta ("boa parte trabalha como autônoma"), sem pontos.

**Onde estudar de graça** (informativo, sem pontos): cursos públicos e gratuitos na
cidade, presenciais primeiro, até 5. Se não houver, quantas cidades do estado têm.
Cursos de rede pública que cobram mensalidade (algumas faculdades municipais) não contam.

**Quando a formação não entra na nota:** ocupações técnicas (ex.: técnicos de enfermagem,
que se formam no ensino médio técnico) e famílias que dividem o curso com outras não têm
curso ligado. Para elas a formação fica fora e a confiança não cai; a resposta explica
por quê. Se o Censo não foi importado, o indicador fica "sem dado" e a confiança cai
para média.

**Exemplos reais (RAIS + Censo 2024):**

| Pergunta | Formados por 100 empregos (estado / Brasil) | Pontos | Estudar de graça na cidade |
|---|---|---|---|
| Enfermeiros em Juiz de Fora (MG) | 9,3 / 11,7 | 0 | UFJF |
| Enfermeiros em Picos (PI) | 18,0 / 11,7 | −1 | UFPI e UESPI |
| Médicos clínicos em Picos (PI) | 26,4 / 15,8 | −1 | UFPI |
| Analistas de TI em São Paulo | 15,6 / 20,3 | 0 | FATEC, USP, IFSP… |
| Advogados em Teresina (PI) | 73,2 / 76,7 | 0 + alerta | UESPI e UFPI |
| Professores do ensino médio em BH | 10,6 / 18,5 | +1 | UFMG, UEMG |
| Técnicos de enfermagem em Juiz de Fora | não se aplica | — | — |

**Limites:** o estado é a região usada (formados se mudam, mas é a melhor aproximação
disponível); a família CBO principal recebe todos os formados do curso (ex.: Medicina
fica só em médicos clínicos).

### Evolução dos formados (Censos 2019–2024)

Com os seis Censos importados, a análise mostra como os formados mudaram desde 2019 e
compara com os empregos formais da mesma área nos mesmos anos. É **informativo, sem
pontos**: a concorrência de hoje já entra no veredito pelo indicador 5.

| Formados − empregos (variação no período) | Frase |
|---|---|
| 10 pontos percentuais ou mais | a concorrência de recém-formados tende a aumentar |
| entre −10 e +10 | formados e empregos crescem no mesmo ritmo |
| −10 ou menos | a concorrência de recém-formados tende a diminuir |
| empregos com salto no período | não dá para comparar os dois ritmos |

**Dois cuidados achados nos dados reais:**
- **Códigos de curso mudaram em 2024.** A revisão da CINE trocou 14 códigos de computação
  (ex.: Sistemas de informação `0615S02` → `0613S01`). Sem corrigir, os formados em TI no
  Nordeste "subiam 1075%". Agora os Censos antigos são gravados com o código atual
  (`CursosDaOcupacao.CodigoAtual`) e a série fica contínua (Brasil: 42 mil → 96 mil).
- **Salto nos empregos.** Professores do ensino médio em MG passam de 30 mil para 68 mil
  empregos em 2024. Comparar com isso daria "a concorrência tende a diminuir" por causa de
  um ano atípico; quando o detector de salto acha um salto no período, a frase só avisa.

O formato também mudou um pouco: até 2021 o arquivo de instituições se chama
`MICRODADOS_CADASTRO_IES` e, em 2020, a coluna do curso é `CO_CINE_ROTULO2`.

| Pergunta | Formados 2019 → 2024 | Empregos no período | Frase |
|---|---|---|---|
| Enfermeiros em Juiz de Fora (MG) | +42,3% | +37,2% | mesmo ritmo |
| Analistas de TI em São Paulo | +118,1% | +49,6% | tende a aumentar |
| Analistas de TI no Nordeste | +168,3% | +48,0% | tende a aumentar |
| Advogados no Brasil | −18,9% | +34,6% | tende a diminuir |
| Enfermeiros em Picos (PI) | +8,3% | +81,2%, salto em 2023 | não dá para comparar |

### Cidade, estado, região ou Brasil (depois da Fase 3)

**Problema real:** *"Vale a pena estudar para o setor de desenvolvimento no Piauí?"*
respondia "Em qual cidade?". Exigir cidade atrapalhava quem pensa no estado, na região ou
no país.

**Agora:** a análise funciona em quatro níveis, com as mesmas regras de pontos:

| Pergunta sobre | Comparação | Indicadores que pontuam |
|---|---|---|
| Cidade | estado e Brasil | os 5 (tendência, salário, ganho real, concentração, formados) |
| Estado ou região | Brasil | os 5 |
| Brasil inteiro | nenhuma | tendência, salário e ganho real; formados só informativo |

Sem lugar na pergunta, a análise é do Brasil e a resposta avisa. No Brasil não há
concentração (o Brasil comparado com ele mesmo é sempre 1) e a razão de formados não
pontua; ela também não vai para a IA, porque o modelo local opinava sobre ela ("muita" numa
tentativa, "pouca" na outra). Em estado e região, "onde estudar de graça" lista as cidades
com mais formados em cursos públicos.

**Exemplos reais:**

| Pergunta | Veredito | Destaques |
|---|---|---|
| Analistas de TI no Piauí | 🟡 Depende (2, média) | 8,4% ao ano; profissão rara em PI; 56 formados por 100 empregos (Brasil: 20,3) |
| Analistas de TI no Nordeste | 🟡 Depende (1, alta) | 8,3% ao ano; rara na região; 42,8 formados por 100 empregos |
| Analistas de TI no Brasil | 🟢 Boa aposta (3, alta) | 7,7% ao ano; salário 151% acima da média do país |
| Enfermeiros em MG | 🟡 Depende (2, alta) | salário perdendo para a inflação (−2,3% ao ano) |

### Ajuste no detector de salto (achado ao validar a Fase 3)

A série de salário real dos enfermeiros em Picos subiu três anos (+29%, +21%, +13%) e
caiu dois (−11%, −15%). O maior ano "explicava" a variação total, e o detector chamava
isso de salto, mas o ritmo típico (12,7%) era **maior** que a média (6,1%): o ano grande
não estava inflando nada. Agora o salto só conta quando empurra a média para longe do
ritmo típico (salto para cima com mediana abaixo da média, ou o contrário). Os alertas
legítimos de Picos (técnicos de enfermagem: emprego em 2025, salário em 2023) continuam.

---

## Fase 4 — Negócio e CNPJ ✅

**Perguntas novas:** "Vale a pena abrir uma padaria em Juiz de Fora?" e "Como está o
mercado da empresa 00.000.000/0001-91?"

**Dados:** RAIS por setor (classe CNAE de 5 dígitos) no DataViva; população (SIDRA 6579) e
PIB (SIDRA 5938) do IBGE; cadastro do CNPJ pela BrasilAPI.

**De "padaria" para o código:** o catálogo CNAE (1.300 subclasses) é carregado no banco e a
busca procura nas subclasses ("padaria" está em "Padaria e confeitaria…", classe 47211). Como
a CNAE não usa palavras do dia a dia ("farmácia" é "comércio varejista de produtos
farmacêuticos"), há uma lista feita à mão de ~80 nomes populares (`NomesDeNegocio`):
farmácia, academia, pet shop, oficina mecânica, salão de beleza, hamburgueria…

**Lógica (`AvaliadorSetor`, mesma interface do avaliador de carreira):**

| Indicador | Quando | Pontos |
|---|---|---|
| Crescimento do emprego no setor por ano | sempre (mesma regra da carreira: `TendenciaEmprego`) | +2 acima de 3%; +1 de 0 a 3%; −2 se diminui |
| Habitantes por emprego do setor, comparado com o Brasil | comércio e serviços para quem mora no lugar (seções G, I, P, Q, R, S) | +1 com 1,5× ou mais (espaço); −1 com 0,67× ou menos (muita oferta) |
| PIB por habitante, comparado com o Brasil | idem | +1 com 1,25× ou mais; −1 com 0,75× ou menos |
| Concentração do setor (quociente locacional) | indústria, agro e outros que vendem para fora | +1 polo (1,2× ou mais, se não estiver encolhendo); −1 raro (abaixo de 0,5×) |

Verde a partir de **2 pontos** (o máximo é 4; na carreira, que tem mais indicadores, é 3).
No Brasil inteiro só a tendência pontua (não há com quem comparar). Salário médio do setor
é informativo.

**Por que separar comércio de indústria:** uma padaria vende para quem mora perto, então
importa quanta gente há para cada emprego do setor e quanto dinheiro circula. Uma fábrica de
pães vende para outras cidades: população e renda locais dizem pouco, e ter muitas fábricas
por perto (polo) ajuda com fornecedores e mão de obra.

**Cuidados:** a análise é sobre o **mercado do setor**, nunca "invista nesta empresa", e
todas as respostas dizem isso. Os sócios do CNPJ **não aparecem** (LGPD): o cliente nem lê o
campo `qsa`. Contatos (telefone, e-mail) também ficam de fora. O chat usa um prompt próprio
(`redacao_negocio.md`) que proíbe dizer "abra", "invista" ou avaliar a empresa.

**Exemplos reais (RAIS 2020–2025, PIB 2023):**

| Pergunta | Veredito | Destaques |
|---|---|---|
| Padaria em Juiz de Fora | 🟡 Depende (0, alta) | +1,6% ao ano, igual ao Brasil; 291 habitantes por emprego (Brasil: 756), muita oferta |
| Padaria em Picos (PI) | 🟡 Depende (1, baixa) | poucos empregos, tendência do estado; 4.335 habitantes por emprego, espaço; renda baixa |
| Farmácia em Belo Horizonte | 🟡 Depende (0, alta) | +3,0% ao ano; 174 habitantes por emprego (Brasil: 351), muita oferta |
| Cabeleireiro em Belo Horizonte | 🟡 Depende (1, alta) | +5,0% ao ano; muita oferta para a população |
| Academia no Piauí | 🟢 Boa aposta (2, alta) | +21,8% ao ano; 2.382 habitantes por emprego (Brasil: 1.284); renda baixa |
| Fábrica de pães em Juiz de Fora | 🟢 Boa aposta (3, média) | salto em 2022 em todo o Brasil (reclassificação), ritmo típico 6,1%; polo (2,1×) |
| Desenvolvimento de software em São Paulo | 🟢 Boa aposta (3, alta) | +8,3% ao ano; polo (2,8×) |
| CNPJ do Banco do Brasil (Brasília) | 🔴 Cuidado (−2, alta) | bancos em Brasília: −0,4% ao ano, enquanto no Brasil crescem 2,4% |

**Limites:**
- A RAIS não vê negócios sem empregados (MEI, autônomos), comuns em salões e lanchonetes.
- O PIB por habitante usa a população do ano mais próximo (o IBGE não estimou 2022–2023) e
  pode exagerar a renda de cidades com grandes indústrias.
- Classes CNAE largas misturam negócios (pet shop está em "outros produtos novos", com
  floriculturas e suvenires).
- A BrasilAPI limita pedidos em sequência (HTTP 429); a análise responde 503 e o CNPJ fica
  7 dias em cache depois da primeira consulta.

---

## Fase 5 — Agora (CAGED) ✅

**Pergunta nova:** "Está contratando neste momento?" A RAIS vai só até 2025; o Novo CAGED
mostra os últimos 12 meses (hoje, outubro de 2025 a setembro de 2026).

**Dados:** três arquivos por mês no FTP do Ministério do Trabalho (PDET), em `.7z`:

| Arquivo | O que é | Como entra |
|---|---|---|
| `CAGEDMOV` | Movimentações declaradas no prazo (~4,5 milhões de linhas, 450 MB por mês) | Somadas no mês da movimentação |
| `CAGEDFOR` | Declaradas depois do prazo, de meses anteriores | Somadas no mês em que a movimentação aconteceu |
| `CAGEDEXC` | Declarações excluídas | Descontadas (sinal negativo) |

O importador soma por mês, cidade e família CBO (e, à parte, classe CNAE) e grava só os
totais: ~260 mil linhas por mês em cada tabela. Os 36 arquivos (614 MB) entram em ~4 min.

**Particularidades dos arquivos:** texto UTF-8 com ";"; município com 6 dígitos (999999 = não
identificado, entra só no Brasil); alguns códigos perderam o zero à esquerda (CBO `10105` =
`010105`, Forças Armadas; subclasse `151201` = `0151201`). Conferência: o saldo do CAGEDMOV de
outubro de 2025 dá +85.147, o número oficial do mês. Dezembro tem saldo muito negativo
(−618 mil), como todo ano, por causa do fim dos contratos temporários.

**Lógica (`MomentoAtual`, sem pontos):**
- Saldo = admissões − desligamentos nos 12 meses mais recentes importados, no mesmo lugar da
  tendência (a área de cima quando o lugar tem poucos empregos).
- O saldo é comparado com os empregos formais da RAIS no último ano: ≥ +0,5% → "mais
  contratações que demissões"; ≤ −0,5% → "mais demissões que contratações"; entre os dois,
  "quase empatadas".
- Alerta quando o momento contraria a tendência dos últimos anos: crescimento com saldo ≤ −0,5%
  ("pode ser o começo de uma mudança"); queda com saldo ≥ +0,5% ("pode ser sinal de recuperação").
- Menos de 30 movimentações em 12 meses: avisa que o número muda muito de um mês para outro.
- Não pontua por enquanto: um ano de CAGED é pouco para calibrar limites. Decidir os pontos
  depois de ver mais casos.

**Exemplos reais (out/2025 a set/2026):**

| Pergunta | Tendência RAIS (2020–2025) | Saldo CAGED 12 meses |
|---|---|---|
| Analistas de TI no Brasil | +7,7% ao ano | +4.160 (+0,8%): mais contratações |
| Técnicos de enfermagem em Juiz de Fora | +4,9% ao ano | +80 (+1,3%) |
| Técnicos de enfermagem em Picos | +28,9% ao ano | +153 (+21,6%) |
| Advogados no Brasil | +8,1% ao ano | −1.509 (−1,1%): **alerta** |
| Professores em MG | +9,8% ao ano | +335 (+0,3%): quase empatado (muitos são estatutários, fora do CAGED) |
| Padaria em Juiz de Fora | +1,6% ao ano | −42 (−2,2%): **alerta** |
| Software no estado de SP | +8,4% ao ano | −3.943 (−4,7%): **alerta** |

**Limites:**
- O CAGED não conta servidores estatutários (a RAIS conta): em áreas com muitos servidores o
  saldo em % parece menor. A resposta avisa isso.
- Um ano de dados: não dá para separar o que é sazonal (dezembro) do que é mudança de rumo
  além da janela de 12 meses completos.
- Atualizar: baixar os arquivos do mês novo no PDET e rodar `importar-caged` na pasta de novo
  (cada arquivo substitui só as suas linhas). As tabelas ocupam ~1 GB.

---

## Fase 6 — Vitrine 🟡 (falta publicar)

**Chatbot em React** (TypeScript + Tailwind) em http://localhost:5029, servido pela própria API.
A primeira versão era uma página com um campo de pergunta; virou uma conversa:
- **Fluxo guiado** com perguntas prontas, para levar a pessoa ao que o sistema sabe responder:
  profissão ou negócio (busca nos catálogos oficiais, que mostra os títulos da CBO e da CNAE, ou
  sugestões) → lugar (Brasil, estado, região ou cidade) → o que quer saber (vale a pena, está
  contratando, concorrência). Também há "O que você sabe fazer?" e a análise por CNPJ.
- **Conversa com contexto:** depois de uma resposta, "e em Teresina?" mantém a profissão e "e
  técnico de enfermagem?" mantém o lugar. Botões sugerem a continuação: comparar com o Brasil, outro
  lugar, outra profissão ou um negócio no mesmo lugar, entender os números.
- Cada resposta mostra o veredito, o texto, os motivos, gráficos de emprego e salário ano a ano,
  todos os números, fontes e avisos. Funciona no celular e no tema escuro.
- **Comparação entre dois lugares** ("compare Picos e Teresina", ou os botões "Comparar com o
  Brasil" e "Comparar com outro lugar"): os dois lugares lado a lado, com a conclusão calculada
  pelo código. Ex. real: negócio de software em Picos × Teresina → os dois +1 ponto, "parecidos".
- **Estabelecimentos do ramo** (IBGE CEMPRE, pela API do SIDRA): a análise de negócio diz quantas
  lojas existem e a concorrência passa a ser habitantes por estabelecimento. Ex. real: livraria em
  Picos, 23 estabelecimentos, 3.749 habitantes por estabelecimento (Brasil 4.434).
- **Ranking de cidades** ("quais cidades do Nordeste mais contratam em TI?"): as cidades da área
  ordenadas pelas contratações com carteira dos últimos 12 meses (CAGED). Ex. real: Recife 2.769,
  Fortaleza 1.663, Salvador 1.247. Cada indicador da análise também mostra a conta que o gerou.
- **CNPJ de empresa grande** compara o setor na cidade da empresa com o Brasil. Ex. real: Magazine
  Luiza → varejo em Franca −3 × Brasil −2, com aviso de que a sede pesa nos números de Franca.
- Conferido com a IA real: "eletricista" escolhido na busca vai para a CBO 7156 (a busca escrita
  caía em 3413), Curitiba → Depende; depois "E em Florianópolis?" manteve a profissão → Cuidado.

**Proteções de custo:**
- Limite de 30 perguntas por hora por IP (já existia desde a Fase 2). Na hospedagem, com
  `Publicacao:AtrasDeProxy=true`, o limite usa o IP real e não o do proxy.
- Teto diário de gasto com a IA paga (`Ia:TetoDiarioUsd`, padrão US$ 2), somado na tabela
  `uso_ia` com a tabela de preços oficial (Opus 5.5: US$ 4 / US$ 20 por milhão de tokens de
  entrada / saída; Haiku 5.5: US$ 0,10 / US$ 0,50). No teto, o chat avisa e indica as rotas de
  análise, que não usam IA. A IA local não tem custo e nunca bate no teto.

**Avaliação da IA:** 30 perguntas com gabarito em `avaliacao/perguntas.json` (18 de carreira,
8 de negócio, 4 fora do tema ou sem dados), rodadas com `avaliar-chat`. Cada resposta é
conferida: intenção, profissão (CBO) ou negócio (CNAE), lugar, se havia dados, se o texto veio
da IA e se a primeira frase concorda com o veredito. Resultado em [AVALIACAO.md](AVALIACAO.md).

| Rodada | Modelo | Sem falhas | O que falhou |
|---|---|---|---|
| 1ª | qwen3.5:4b (local) | 26 de 30 (87%) | "eletricista" → CBO 3413 (técnicos marítimos); "está contratando operador de caixa?" entendido como negócio; 3 aberturas que contradiziam o veredito ("Sim, parece uma boa aposta" com Depende) |
| 2ª | qwen3.5:4b (local) | 30 de 30 (100%), 62 s por pergunta | — |

Correções entre as rodadas: "eletricista" em `NomesDeProfissao`; negócio sem negócio nem CNPJ,
mas com profissão, vira carreira (código, não IA); na carreira, os fatos dizem com que frase
começar e o código descarta o texto cuja primeira frase traz a marca de outro veredito (como já
era no negócio).

**O que a conferência automática não pega:** lendo as 30 respostas da 2ª rodada, as de
carreira estão corretas, mas 4 das 8 de negócio trocam o sentido de uma frase, sem errar número
(os números são conferidos pelo código): "o setor em Picos está crescendo" (o crescimento é do
Piauí), "mais empregos formais do que pessoas na cidade" e "muitos empregos para cada pessoa"
(o indicador é habitantes por emprego, ao contrário), e "menor que a média global" (inventado).
Nessas respostas a IA quase não cita números, embora o prompt peça dois. Correção: o código
agora descarta o texto de negócio que cita menos de dois números dos motivos (anos e contagens
pequenas não contam) e usa o texto padrão. **Ainda não reavaliado com a IA real** (a rodada foi
cancelada). Próximo passo: reavaliar e repetir a avaliação com a IA da Anthropic.

**Publicação:** `Dockerfile` (gera a tela em React e a API; imagem conferida rodando contra o banco local), CI no GitHub
Actions (`.github/workflows/ci.yml`) e README. **Falta:** escolher a hospedagem, criar o
repositório no GitHub e configurar o banco e a chave da IA em produção.

---

## Glossário

| Termo | Significado |
|---|---|
| **RAIS** | Relação Anual de Informações Sociais: registro anual de todo emprego formal do país |
| **CAGED** | Cadastro mensal de admissões e demissões do emprego formal |
| **CBO** | Classificação Brasileira de Ocupações. Família = 4 dígitos (ex.: 3222) |
| **CNAE** | Classificação Nacional de Atividades Econômicas: o setor da empresa |
| **Vínculo** | Um emprego formal ativo |
| **CAGR** | Crescimento médio anual composto: "quanto cresceu por ano, em média" |
| **Quociente locacional** | Peso da profissão na cidade ÷ peso dela no Brasil. Acima de 1 = cidade forte na área |
| **IPCA** | Índice oficial de inflação, usado para comparar salários de anos diferentes |
