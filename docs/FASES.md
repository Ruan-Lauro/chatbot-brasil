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
| 2b | Agente na nuvem | Mesmo chat com a API da Anthropic, para a versão pública | 🟡 Implementada; falta testar com chave e o teto de gasto |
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
    class F0,F1,F2 pronta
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
| 3 a 5 | 🟢 **Boa aposta** |
| 0 a 2 | 🟡 **Depende** |
| negativo | 🔴 **Cuidado** |

| Confiança | Quando |
|---|---|
| **Alta** | Os 4 indicadores tinham dados |
| **Média** | 2 ou 3 indicadores tinham dados |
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

**Ainda falta:** teste real com uma chave, e o **teto diário de gasto** (tabela `uso_ia`
somando tokens; acima do limite, o chat responde com o texto padrão, sem chamar a IA).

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
