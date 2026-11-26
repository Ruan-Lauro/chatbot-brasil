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
| 2 | Agente | Chat: a IA entende a pergunta e explica o veredito | ⏳ Próxima |
| 3 | Educação | Quantas pessoas se formam na área (concorrência) | ⏳ |
| 4 | Negócio | Análise de setor e de CNPJ ("vale a pena abrir aqui?") | ⏳ |
| 5 | Agora | Contratações e demissões dos últimos 12 meses | ⏳ |
| 6 | Vitrine | Tela com gráficos, avaliação da IA e publicação | ⏳ |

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
    class F0,F1 pronta
```

As fases 3, 4 e 5 não dependem umas das outras: cada uma só adiciona uma fonte e um
indicador novos, sem mexer no resto.

---

## Os dados

| Fonte | O que traz | Como acessamos | Usada na fase |
|---|---|---|---|
| **RAIS** (Ministério do Trabalho), via **DataViva** | Empregos formais e salário médio, por ocupação (CBO) e por setor (CNAE), de 2006 a 2025, por município, estado e Brasil | API `api.dataviva.info` | 0, 1, 4 |
| **IBGE – SIDRA** | População estimada (tabela 6579), IPCA (tabela 1737) e, depois, PIB municipal e renda | API `servicodados.ibge.gov.br` | 0, 1, 4 |
| **IBGE – Localidades** | Lista oficial dos 5.571 municípios, com o código de 7 dígitos | API, carregada uma vez no banco | 0 |
| **Catálogo CBO** (via DataViva) | 2.694 ocupações e suas 624 famílias | API, carregado uma vez no banco | 0 |
| **INEP – Censo da Educação Superior** | Cursos, matrículas e concluintes por curso, cidade e rede (pública/privada) | Arquivos anuais, importados para o banco | 3 |
| **BrasilAPI – CNPJ** | Situação da empresa, atividade principal (CNAE), cidade e porte | API | 4 |
| **Novo CAGED** | Admissões e demissões de cada mês, por ocupação e cidade | Arquivos mensais, importados para o banco | 5 |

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

### Do total de pontos ao veredito

| Pontos | Veredito |
|---|---|
| 3 a 5 | 🟢 **Boa aposta** |
| 0 a 2 | 🟡 **Depende** |
| negativo | 🔴 **Cuidado** |

| Confiança | Quando |
|---|---|
| **Alta** | Os 4 indicadores tinham dados |
| **Média** | 2 ou 3 indicadores tinham dados |
| **Baixa** | Menos de 50 empregos na cidade, só 1 indicador, ou série com menos de 3 anos |

As regras comparam o valor **arredondado que o usuário vê**. Se a tela mostra "3,0%", a
regra também usa 3,0, e o texto nunca contradiz a pontuação. Os limites ficam em
`RegrasCarreira` e podem ser ajustados no `appsettings.json`.

### Exemplos reais (RAIS 2020–2025)

| Pergunta | Veredito | Por quê |
|---|---|---|
| Técnico de enfermagem em Juiz de Fora | 🟢 4 pts · alta | +4,9%/ano · salário 12,6% acima da média · +2,0%/ano acima da inflação · polo (1,6×) |
| Analista de TI em São Paulo | 🟢 5 pts · alta | +8,0%/ano · salário R$ 10.979 · polo (3,1×) |
| Analista de TI em Serra do Salitre (MG) | 🟡 2 pts · **baixa** | Só 5 empregos: usa a tendência de MG (+6,9%) · profissão rara na cidade |
| Operador de caixa em Belo Horizonte | 🟡 0 pts · alta | +1,0%/ano (Brasil: 3,3%) · salário 53,5% abaixo da média |
| Telemarketing em São Paulo | 🔴 −2 pts · alta | −10,9%/ano · salário 62,9% abaixo da média |

---

## Fase 2 — Agente (chat com IA) ⏳ próxima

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

- **Chamada 1, extrair:** a IA devolve um JSON com formato obrigatório. No teste, o
  `qwen3.5:4b` entendeu "moço do caixa em BH, últimos 10 anos" como Belo Horizonte, 10
  anos, em ~10 s.
- **Conferência:** todo número no texto da IA precisa existir nos indicadores. Se não
  existir, a resposta usa um texto padrão montado por template.
- **Avisos obrigatórios** (só emprego formal, fonte, "não é recomendação de
  investimento") são colados pelo código, sem depender da IA lembrar.

**Pronto quando:** `POST /api/v1/chat` responde perguntas livres, inclusive com a
resposta "sem dados" quando cabe.

---

## Fase 3 — Educação ⏳

**Pergunta nova:** "Tem muita gente se formando nisso? Dá para estudar de graça perto?"

**Dados:** Censo da Educação Superior (INEP), importado para o PostgreSQL.

**Lógica:**
- **Tabela curso → ocupação**, montada à mão para os ~50 cursos mais procurados
  (ex.: Enfermagem → famílias 2235 e 3222).
- **Pressão de formados** = concluintes por ano na região ÷ empregos existentes. Muita
  gente se formando para poucas vagas vira ponto negativo.
- **Oferta pública:** existe curso em universidade ou instituto federal/estadual na
  cidade ou na região?
- Entra como **5º indicador** do veredito, e o aviso "ainda não avaliamos quantas
  pessoas se formam" sai da resposta.

---

## Fase 4 — Negócio e CNPJ ⏳

**Pergunta nova:** "Vale a pena abrir uma padaria em Juiz de Fora?" ou "Como está o
mercado desta empresa (CNPJ)?"

**Dados:** BrasilAPI (CNPJ → CNAE), RAIS por setor (CNAE) no DataViva, e PIB e renda
do IBGE.

**Lógica (`AvaliadorSetor`, mesma interface do avaliador de carreira):**
- Tendência dos empregos do setor na cidade, no estado e no Brasil.
- **Habitantes por emprego do setor:** muitos habitantes para poucos negócios indica
  espaço; poucos indica saturação.
- Renda local (PIB per capita) e vocação econômica da cidade (índices de complexidade
  do DataViva).

**Cuidados:** a análise é sobre o **mercado do setor**, nunca "invista nesta empresa",
porque isso seria recomendação de investimento. Os sócios do CNPJ **não aparecem**,
por serem dados pessoais (LGPD).

---

## Fase 5 — Agora (CAGED) ⏳

**Pergunta nova:** "Está contratando neste momento?"

**Dados:** microdados mensais do Novo CAGED, importados para o PostgreSQL.

**Lógica:** saldo de admissões menos demissões nos últimos 12 meses, por ocupação e
cidade. Corrige o atraso da RAIS e pode virar mais um indicador, ou um alerta quando o
momento atual contradiz a tendência dos últimos anos.

---

## Fase 6 — Vitrine ⏳

- Tela de chat com gráficos das séries (emprego, salário real).
- ~30 perguntas de teste para medir a qualidade das respostas da IA.
- Proteções de custo: limite de perguntas por IP e teto diário de gasto com IA.
- Publicação (deploy) e CI rodando os testes a cada push.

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
