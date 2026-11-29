import { describe, expect, it } from "vitest";
import {
  avancar,
  boasVindas,
  contextoDoEntendimento,
  depoisDaResposta,
  estadoInicial,
  montarPergunta,
  perguntaLivre,
  type Assunto,
  type EstadoFluxo,
  type Opcao,
} from "./fluxo";
import { BRASIL, ESTADOS, REGIOES, type Lugar } from "../geografia";
import type { Entendimento, RespostaChat } from "../tipos";

const enfermagem: Assunto = { tipo: "carreira", cbo: "3222", nome: "Técnicos e auxiliares de enfermagem", titulo: "técnico de enfermagem" };
const padaria: Assunto = { tipo: "negocio", cnae: "47211", nome: "Padaria", titulo: "uma padaria" };
const juizDeFora: Lugar = { nivel: "municipio", codigo: "3136702", nome: "Juiz de Fora (MG)" };

const rotulos = (opcoes: Opcao[] | undefined) => (opcoes ?? []).map((o) => o.rotulo);
const opcoesDe = (passo: { mensagens: { interacao?: { tipo: string } }[] }) => {
  const i = passo.mensagens.at(-1)?.interacao;
  return i && "opcoes" in i ? (i.opcoes as Opcao[]) : i && "sugestoes" in i ? (i.sugestoes as Opcao[]) : [];
};

function entendimento(parcial: Partial<Entendimento>): Entendimento {
  return {
    intencao: "carreira", ocupacao: null, cboFamilia: null, municipio: null, codigoMunicipio: null, anos: 5,
    local: null, nivelLocal: null, setor: null, cnaeClasse: null, codigoLocal: null, ...parcial,
  };
}

function resposta(parcial: Partial<RespostaChat>): RespostaChat {
  return {
    resposta: "Sim, parece uma boa aposta.", dadosSuficientes: true, entendimento: null, veredito: null,
    indicadores: [], fontes: [], avisos: [], sugestao: null, textoGeradoPorIa: true, modelo: null, series: null, ...parcial,
  };
}

describe("boas-vindas", () => {
  it("explica o que o chat faz e oferece os caminhos", () => {
    const m = boasVindas();
    expect(m.texto).toContain("dados oficiais");
    expect(rotulos(m.interacao && "opcoes" in m.interacao ? m.interacao.opcoes : [])).toEqual([
      "Avaliar uma profissão",
      "Abrir um negócio",
      "Mercado de uma empresa (CNPJ)",
      "O que você sabe fazer?",
      "Escrever minha pergunta",
    ]);
  });
});

describe("fluxo guiado de profissão", () => {
  it("pergunta a profissão com busca e sugestões", () => {
    const passo = avancar(estadoInicial, { tipo: "carreira" });
    const interacao = passo.mensagens[0].interacao;
    expect(interacao?.tipo).toBe("busca");
    expect(interacao && "fonte" in interacao && interacao.fonte).toBe("ocupacoes");
    expect(rotulos(opcoesDe(passo))).toContain("Técnico de enfermagem");
  });

  it("depois da profissão pergunta onde", () => {
    const passo = avancar(estadoInicial, { tipo: "assunto", assunto: enfermagem });
    expect(passo.estado.assunto).toEqual(enfermagem);
    expect(rotulos(opcoesDe(passo))).toEqual(["Brasil inteiro", "Um estado", "Uma região", "Uma cidade"]);
  });

  it("estado e região mostram a lista; cidade abre a busca", () => {
    const comAssunto: EstadoFluxo = { ...estadoInicial, assunto: enfermagem };
    expect(opcoesDe(avancar(comAssunto, { tipo: "tipoLugar", nivel: "estado" }))).toHaveLength(27);
    expect(rotulos(opcoesDe(avancar(comAssunto, { tipo: "tipoLugar", nivel: "regiao" })))).toEqual(REGIOES.map((r) => r.nome));
    const cidade = avancar(comAssunto, { tipo: "tipoLugar", nivel: "municipio" }).mensagens[0].interacao;
    expect(cidade && "fonte" in cidade && cidade.fonte).toBe("municipios");
  });

  it("depois do lugar pergunta o que a pessoa quer saber", () => {
    const passo = avancar({ ...estadoInicial, assunto: enfermagem }, { tipo: "lugar", lugar: juizDeFora });
    expect(passo.mensagens[0].texto).toContain("técnico de enfermagem em Juiz de Fora (MG)");
    expect(rotulos(opcoesDe(passo))).toEqual(["Vale a pena no geral?", "Está contratando agora?", "Tem muita concorrência?"]);
  });

  it("o tema monta a pergunta e manda os códigos no contexto", () => {
    const passo = avancar({ ...estadoInicial, assunto: enfermagem, lugar: juizDeFora }, { tipo: "tema", tema: "agora" });
    expect(passo.pedido).toEqual({
      pergunta: "Está contratando técnico de enfermagem em Juiz de Fora (MG) agora?",
      contexto: {
        intencao: "carreira", ocupacao: "Técnicos e auxiliares de enfermagem", cboFamilia: "3222",
        local: "Juiz de Fora (MG)", nivelLocal: "municipio", codigoLocal: "3136702",
      },
    });
  });

  it("Brasil inteiro vai direto para o tema", () => {
    const passo = avancar({ ...estadoInicial, assunto: enfermagem }, { tipo: "tipoLugar", nivel: "brasil" });
    expect(passo.estado.lugar).toEqual(BRASIL);
    expect(passo.mensagens[0].texto).toContain("no Brasil");
  });
});

describe("perguntas montadas", () => {
  it.each([
    [enfermagem, BRASIL, "geral", "Vale a pena trabalhar como técnico de enfermagem no Brasil?"],
    [enfermagem, ESTADOS.find((e) => e.sigla === "SP")!, "geral", "Vale a pena trabalhar como técnico de enfermagem no estado de São Paulo?"],
    [enfermagem, REGIOES[1], "concorrencia", "Tem muita concorrência para técnico de enfermagem na região Nordeste? Quantos se formam na área?"],
    [padaria, juizDeFora, "geral", "Vale a pena abrir uma padaria em Juiz de Fora (MG)?"],
    [padaria, juizDeFora, "agora", "Como está o mercado para abrir uma padaria em Juiz de Fora (MG) agora?"],
  ] as const)("%o %o %s", (assunto, lugar, tema, esperado) => {
    expect(montarPergunta(assunto, lugar, tema)).toBe(esperado);
  });
});

describe("negócio e CNPJ", () => {
  it("o negócio manda a classe CNAE no contexto", () => {
    const passo = avancar({ ...estadoInicial, assunto: padaria, lugar: juizDeFora }, { tipo: "tema", tema: "geral" });
    expect(passo.pedido?.contexto).toMatchObject({ intencao: "negocio", cnaeClasse: "47211", setor: "Padaria" });
  });

  it("CNPJ digitado vira a pergunta do mercado da empresa", () => {
    const passo = avancar(estadoInicial, { tipo: "cnpjDigitado", cnpj: "00.000.000/0001-91" });
    expect(passo.pedido).toEqual({ pergunta: "Como está o mercado do CNPJ 00.000.000/0001-91?", contexto: null });
  });
});

describe("contexto da conversa", () => {
  it("vem do entendimento da resposta", () => {
    expect(contextoDoEntendimento(entendimento({
      intencao: "carreira", ocupacao: "Advogados", cboFamilia: "2410", local: "Nordeste", nivelLocal: "regiao", codigoLocal: "2",
    }))).toEqual({
      intencao: "carreira", ocupacao: "Advogados", cboFamilia: "2410", setor: null, cnaeClasse: null,
      local: "Nordeste", nivelLocal: "regiao", codigoLocal: "2",
    });
  });

  it("sem profissão nem negócio não há contexto", () => {
    expect(contextoDoEntendimento(entendimento({ intencao: "fora_do_escopo" }))).toBeNull();
    expect(contextoDoEntendimento(null)).toBeNull();
  });

  it("pergunta escrita vai com o contexto da última resposta", () => {
    const contexto = { intencao: "carreira" as const, cboFamilia: "3222", ocupacao: "Técnicos", local: "Juiz de Fora (MG)", nivelLocal: "municipio" as const, codigoLocal: "3136702" };
    const passo = perguntaLivre({ ...estadoInicial, contexto }, "E em Teresina?");
    expect(passo.pedido).toEqual({ pergunta: "E em Teresina?", contexto });
  });
});

describe("depois da resposta", () => {
  const advogadoNordeste = resposta({
    entendimento: entendimento({ ocupacao: "Advogados", cboFamilia: "2410", local: "Nordeste", nivelLocal: "regiao", codigoLocal: "2" }),
  });

  it("guarda o contexto e oferece os próximos passos", () => {
    const passo = depoisDaResposta(estadoInicial, advogadoNordeste);
    expect(passo.estado.contexto?.cboFamilia).toBe("2410");
    expect(rotulos(opcoesDe(passo))).toEqual([
      "Comparar com o Brasil", "Comparar com outro lugar", "Ver em outro lugar", "Outra profissão na região Nordeste",
      "Abrir um negócio na região Nordeste", "Entender os números", "Menu inicial",
    ]);
  });

  it("comparar com o Brasil manda o Brasil como segundo lugar", () => {
    const depois = depoisDaResposta(estadoInicial, advogadoNordeste);
    const comparar = opcoesDe(depois).find((o) => o.rotulo === "Comparar com o Brasil")!;
    expect(avancar(depois.estado, comparar.acao).pedido).toEqual({
      pergunta: "Compare Advogados na região Nordeste com o Brasil",
      contexto: depois.estado.contexto,
      compararCom: { local: "Brasil", nivelLocal: "brasil", codigoLocal: "" },
    });
  });

  it("comparar com outro lugar pergunta onde e manda os dois lugares", () => {
    const depois = depoisDaResposta(estadoInicial, advogadoNordeste);
    const comparar = avancar(depois.estado, opcoesDe(depois).find((o) => o.rotulo === "Comparar com outro lugar")!.acao);
    expect(comparar.mensagens[0].texto).toContain("Comparar Advogados na região Nordeste com qual lugar?");
    expect(rotulos(opcoesDe(comparar))).toContain("Uma cidade");

    const teresina: Lugar = { nivel: "municipio", codigo: "2211001", nome: "Teresina (PI)" };
    const passo = avancar(comparar.estado, { tipo: "lugar", lugar: teresina });
    expect(passo.pedido).toEqual({
      pergunta: "Compare Advogados na região Nordeste com Teresina (PI)",
      contexto: depois.estado.contexto,
      compararCom: { local: "Teresina (PI)", nivelLocal: "municipio", codigoLocal: "2211001" },
    });
    expect(passo.estado.comparando).toBe(false);
  });

  it("ver em outro lugar mantém a profissão e pergunta onde", () => {
    const depois = depoisDaResposta(estadoInicial, advogadoNordeste);
    const outro = avancar(depois.estado, opcoesDe(depois).find((o) => o.rotulo === "Ver em outro lugar")!.acao);
    expect(outro.estado.assunto).toMatchObject({ tipo: "carreira", cbo: "2410" });
    expect(rotulos(opcoesDe(outro))).toContain("Uma cidade");
  });

  it("abrir um negócio no mesmo lugar pergunta o tipo de negócio e guarda o lugar", () => {
    const depois = depoisDaResposta(estadoInicial, advogadoNordeste);
    const negocio = avancar(depois.estado, opcoesDe(depois).find((o) => o.rotulo.startsWith("Abrir um negócio"))!.acao);
    expect(negocio.estado.lugar).toMatchObject({ nivel: "regiao", codigo: "2" });
    const escolhido = avancar(negocio.estado, { tipo: "assunto", assunto: padaria });
    expect(rotulos(opcoesDe(escolhido))).toContain("Vale a pena abrir?"); // já tem lugar: vai direto ao tema
  });

  it("no Brasil não oferece comparar com o Brasil", () => {
    const brasil = resposta({ entendimento: entendimento({ cboFamilia: "2410", ocupacao: "Advogados", local: "Brasil", nivelLocal: "brasil", codigoLocal: "" }) });
    expect(rotulos(opcoesDe(depoisDaResposta(estadoInicial, brasil)))).not.toContain("Comparar com o Brasil");
  });

  it("cidade com nome repetido vira um botão para cada estado", () => {
    const ambigua = resposta({
      dadosSuficientes: false,
      resposta: "Existem várias cidades chamadas Bom Jesus. De qual estado você está falando?",
      sugestao: { motivo: "Cidade com o mesmo nome em mais de um estado.", dadosDisponiveis: ["Bom Jesus (PI)", "Bom Jesus (RS)"], modeloPergunta: "" },
    });
    const passo = depoisDaResposta({ ...estadoInicial, ultimaPergunta: "Vale a pena ser enfermeiro em Bom Jesus?" }, ambigua);
    const opcoes = opcoesDe(passo);
    expect(rotulos(opcoes)).toEqual(["Bom Jesus (PI)", "Bom Jesus (RS)"]);
    expect(avancar(passo.estado, opcoes[0].acao).pedido?.pergunta).toBe("Vale a pena ser enfermeiro em Bom Jesus (PI)?");
  });

  it("sem dados oferece recomeçar pelos caminhos guiados", () => {
    const semDados = resposta({ dadosSuficientes: false, entendimento: entendimento({ intencao: "fora_do_escopo" }) });
    expect(rotulos(opcoesDe(depoisDaResposta(estadoInicial, semDados)))).toEqual([
      "Avaliar uma profissão", "Abrir um negócio", "O que você sabe fazer?",
    ]);
  });
});

describe("ranking de cidades", () => {
  const rankingNordeste = resposta({
    resposta: "Nos últimos 12 meses…",
    entendimento: entendimento({ ocupacao: "Analistas de tecnologia da informação", cboFamilia: "2124", local: "Nordeste", nivelLocal: "regiao", codigoLocal: "2" }),
    ranking: [
      { municipio: "Recife (PE)", codigoIbge: "2611606", admissoes: 2100, desligamentos: 1900, saldo: 200 },
      { municipio: "Fortaleza (CE)", codigoIbge: "2304400", admissoes: 1800, desligamentos: 1850, saldo: -50 },
    ],
  });

  it("cada cidade do ranking vira um botão para ver a análise dela", () => {
    const passo = depoisDaResposta(estadoInicial, rankingNordeste);
    expect(rotulos(opcoesDe(passo)).slice(0, 2)).toEqual(["Ver Recife (PE)", "Ver Fortaleza (CE)"]);

    const ver = avancar(passo.estado, opcoesDe(passo)[0].acao);
    expect(ver.pedido).toEqual({
      pergunta: "Vale a pena trabalhar como analistas de tecnologia da informação em Recife (PE)?",
      contexto: {
        intencao: "carreira", ocupacao: "Analistas de tecnologia da informação", cboFamilia: "2124", setor: null, cnaeClasse: null,
        local: "Recife (PE)", nivelLocal: "municipio", codigoLocal: "2611606",
      },
    });
  });

  it("no fluxo guiado, estado ou região oferecem o tema das cidades que mais contratam", () => {
    const passo = avancar({ ...estadoInicial, assunto: enfermagem }, { tipo: "lugar", lugar: REGIOES[1] });
    expect(rotulos(opcoesDe(passo))).toContain("Quais cidades mais contratam?");
    const cidade = avancar({ ...estadoInicial, assunto: enfermagem }, { tipo: "lugar", lugar: juizDeFora });
    expect(rotulos(opcoesDe(cidade))).not.toContain("Quais cidades mais contratam?");
  });

  it("a pergunta do ranking é reconhecida pela API", () => {
    expect(montarPergunta(enfermagem, REGIOES[1], "ranking")).toBe("Quais cidades da região Nordeste mais contratam técnico de enfermagem?");
    expect(montarPergunta(padaria, BRASIL, "ranking")).toBe("Quais cidades do Brasil mais contratam no ramo de padaria?");
  });
});

