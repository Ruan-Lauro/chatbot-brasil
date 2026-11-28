# Vale a pena?

Chatbot que responde, em linguagem simples, se **vale a pena trabalhar numa profissão** ou **abrir um
tipo de negócio** numa cidade, estado, região ou no Brasil — com dados públicos oficiais.

> "Vale a pena ser técnico de enfermagem em Juiz de Fora?"
> 🟢 **Boa aposta** · Empregos crescendo 4,9% ao ano, salário 12,6% acima da média da cidade, e nos
> últimos 12 meses o CAGED registrou mais contratações que demissões.

Projeto de portfólio do curso de Programação Orientada a Objetos (Senac), em C# / .NET 10.

## Como funciona

A conversa pode ser **guiada** (botões: profissão ou negócio → lugar → o que quer saber, com busca
nos catálogos oficiais) ou **livre**, e mantém o contexto: depois de uma resposta, "e em Teresina?"
ou "e técnico de enfermagem?" continuam o mesmo assunto.

1. A **IA entende a pergunta** e devolve um JSON validado (profissão, negócio, lugar, período).
2. O **código em C# busca os dados e calcula tudo**: tendência do emprego, salário real,
   concentração, concorrência de recém-formados, saldo de contratações recente.
   **A IA nunca calcula nem inventa números.**
3. A **IA explica o resultado**; o sistema confere cada número do texto e, se algum não estiver
   nos dados, descarta o texto e usa uma resposta montada pelo próprio código.

Falta de dados não é erro: a resposta diz o que falta e o que dá para mostrar.

## Dados

| Fonte | Para quê |
|---|---|
| RAIS (Ministério do Trabalho), via DataViva | Empregos formais e salário por profissão (CBO) e setor (CNAE), 2006–2025 |
| Novo CAGED (Ministério do Trabalho) | Contratações e demissões dos últimos 12 meses |
| IBGE / SIDRA | População, PIB e inflação (IPCA) |
| INEP – Censo da Educação Superior | Formados por curso e onde estudar de graça |
| BrasilAPI | Atividade e cidade de um CNPJ (sem dados de sócios) |

## Rodar na sua máquina

Pré-requisitos: .NET 10 SDK, Docker Desktop e, para o chat, o [Ollama](https://ollama.com) com
`ollama pull qwen3.5:4b`.

```powershell
docker compose up -d
```

```powershell
dotnet run --project src/Chatbot.Api --launch-profile http
```

A tela do chat (React + TypeScript + Tailwind, pasta `web/`) precisa de Node.js 24. Para gerá-la
dentro da API e abrir em **http://localhost:5029**:

```powershell
cd web; npm install; npm run build
```

Para desenvolver a tela com recarga automática, rode `npm run dev` em `web/` e abra
http://localhost:5173 (as chamadas para `/api` vão para a API em 5029). A API fica em
**http://localhost:5029/swagger**.

Testes: `dotnet test` (API) e `npm test` em `web/` (tela). Nenhum usa internet, banco ou IA real.

## Documentação

- [docs/ARQUITETURA.md](docs/ARQUITETURA.md) — camadas, padrões de projeto, banco, API, publicação
- [docs/FASES.md](docs/FASES.md) — roteiro, regras do veredito e exemplos reais
- [docs/DECISOES.md](docs/DECISOES.md) — histórico de decisões
- [docs/AVALIACAO.md](docs/AVALIACAO.md) — 30 perguntas de teste e como a IA se saiu

*Análise educativa com dados públicos; não é recomendação profissional, financeira ou de investimento.*
