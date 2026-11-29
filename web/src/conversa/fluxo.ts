// Roteiro da conversa: perguntas prontas que levam a pessoa ao que o sistema sabe responder,
// e o contexto que faz as continuações funcionarem ("e em Teresina?"). Tudo aqui é função pura:
// recebe o estado e uma ação, devolve o novo estado, as mensagens do robô e (às vezes) a pergunta
// a mandar para a API. Os componentes só desenham.

import { BRASIL, ESTADOS, REGIOES, lugarDoEntendimento, noLugar, type Lugar } from "../geografia";
import type { ContextoConversa, Entendimento, LugarConversa, RespostaChat } from "../tipos";

export type Assunto =
  | { tipo: "carreira"; cbo: string; nome: string; titulo: string }
  | { tipo: "negocio"; cnae: string; nome: string; titulo: string };

export type Tema = "geral" | "agora" | "concorrencia" | "ranking";

export type Acao =
  | { tipo: "menu" }
  | { tipo: "carreira" }
  | { tipo: "negocio" }
  | { tipo: "cnpj" }
  | { tipo: "cnpjDigitado"; cnpj: string }
  | { tipo: "sobre" }
  | { tipo: "livre" }
  | { tipo: "explicar" }
  | { tipo: "assunto"; assunto: Assunto }
  | { tipo: "tipoLugar"; nivel: Lugar["nivel"] }
  | { tipo: "lugar"; lugar: Lugar }
  | { tipo: "tema"; tema: Tema }
  | { tipo: "pergunta"; pergunta: string }
  | { tipo: "outroLugar" }
  | { tipo: "comparar" }
  | { tipo: "verLugar"; lugar: Lugar }
  | { tipo: "compararBrasil" }
  | { tipo: "outroAssunto"; alvo: "carreira" | "negocio" };

export interface Opcao {
  rotulo: string;
  acao: Acao;
}

export type Interacao =
  | { tipo: "opcoes"; opcoes: Opcao[] }
  | { tipo: "busca"; fonte: "ocupacoes" | "setores" | "municipios"; dica: string; sugestoes: Opcao[] }
  | { tipo: "cnpj" };

export interface MensagemBot {
  texto: string;
  interacao?: Interacao;
}

export interface Pedido {
  pergunta: string;
  contexto: ContextoConversa | null;
  /** Segundo lugar, quando a pergunta compara dois lugares. */
  compararCom?: LugarConversa;
}

export interface EstadoFluxo {
  /** O que está sendo escolhido no fluxo guiado. */
  assunto: Assunto | null;
  lugar: Lugar | null;
  /** O assunto da última resposta, mandado junto com a próxima pergunta. */
  contexto: ContextoConversa | null;
  ultimaPergunta: string | null;
  /** O próximo lugar escolhido é o segundo lugar de uma comparação. */
  comparando: boolean;
}

export interface Passo {
  estado: EstadoFluxo;
  mensagens: MensagemBot[];
  pedido?: Pedido;
}

export const estadoInicial: EstadoFluxo = { assunto: null, lugar: null, contexto: null, ultimaPergunta: null, comparando: false };

// ---- Sugestões prontas (códigos conferidos no catálogo CBO e CNAE) ----

const PROFISSOES: [string, string, string][] = [
  ["Técnico de enfermagem", "3222", "Técnicos e auxiliares de enfermagem"],
  ["Desenvolvedor de software", "2124", "Analistas de tecnologia da informação"],
  ["Advogado", "2410", "Advogados"],
  ["Enfermeiro", "2235", "Enfermeiros e afins"],
  ["Motorista de caminhão", "7825", "Motoristas de veículos de cargas em geral"],
  ["Professor de ensino médio", "2321", "Professores do ensino médio"],
];

const NEGOCIOS: [string, string, string][] = [
  ["Padaria", "47211", "uma padaria"],
  ["Farmácia", "47717", "uma farmácia"],
  ["Academia", "93131", "uma academia"],
  ["Restaurante", "56112", "um restaurante"],
  ["Salão de beleza", "96025", "um salão de beleza"],
  ["Pet shop", "47890", "um pet shop"],
  ["Empresa de software", "62015", "uma empresa de software"],
];

const EXEMPLOS = [
  "Vale a pena ser técnico de enfermagem em Juiz de Fora?",
  "De 2020 a 2026 o mercado de desenvolvedor cresceu no Brasil?",
  "Vale a pena abrir uma padaria em Picos (PI)?",
  "Está contratando motorista de caminhão em Goiás agora?",
];

const minusculaInicial = (t: string) => t.charAt(0).toLowerCase() + t.slice(1);

export const assuntoDeProfissao = (cbo: string, nome: string, titulo: string): Assunto =>
  ({ tipo: "carreira", cbo, nome, titulo: minusculaInicial(titulo) });

export const assuntoDeNegocio = (cnae: string, nome: string, titulo: string): Assunto =>
  ({ tipo: "negocio", cnae, nome, titulo: `um negócio de ${titulo.toLowerCase()}` });

const sugestoesProfissao = (): Opcao[] =>
  PROFISSOES.map(([rotulo, cbo, nome]) => ({ rotulo, acao: { tipo: "assunto", assunto: assuntoDeProfissao(cbo, nome, rotulo) } }));

const sugestoesNegocio = (): Opcao[] =>
  NEGOCIOS.map(([rotulo, cnae, titulo]) => ({ rotulo, acao: { tipo: "assunto", assunto: { tipo: "negocio", cnae, nome: rotulo, titulo } } }));

// ---- Mensagens do robô ----

const MENU: Opcao[] = [
  { rotulo: "Avaliar uma profissão", acao: { tipo: "carreira" } },
  { rotulo: "Abrir um negócio", acao: { tipo: "negocio" } },
  { rotulo: "Mercado de uma empresa (CNPJ)", acao: { tipo: "cnpj" } },
  { rotulo: "O que você sabe fazer?", acao: { tipo: "sobre" } },
  { rotulo: "Escrever minha pergunta", acao: { tipo: "livre" } },
];

export function boasVindas(): MensagemBot {
  return {
    texto:
      "Oi! Eu ajudo a decidir se vale a pena trabalhar numa profissão ou abrir um negócio num lugar do Brasil, " +
      "com dados oficiais do emprego formal, da população e da educação. Por onde você quer começar?",
    interacao: { tipo: "opcoes", opcoes: MENU },
  };
}

const opcoes = (texto: string, lista: Opcao[]): MensagemBot => ({ texto, interacao: { tipo: "opcoes", opcoes: lista } });

const perguntaProfissao = (lugar: Lugar | null): MensagemBot => ({
  texto: `Qual profissão você quer avaliar${lugar ? ` ${noLugar(lugar)}` : ""}? Escreva o nome ou escolha uma:`,
  interacao: { tipo: "busca", fonte: "ocupacoes", dica: "Ex.: eletricista, contador, cozinheiro", sugestoes: sugestoesProfissao() },
});

const perguntaNegocio = (lugar: Lugar | null): MensagemBot => ({
  texto: `Que tipo de negócio você quer abrir${lugar ? ` ${noLugar(lugar)}` : ""}? Escreva ou escolha um:`,
  interacao: { tipo: "busca", fonte: "setores", dica: "Ex.: lanchonete, oficina mecânica, livraria", sugestoes: sugestoesNegocio() },
});

const LUGARES: Opcao[] = [
  { rotulo: "Brasil inteiro", acao: { tipo: "tipoLugar", nivel: "brasil" } },
  { rotulo: "Um estado", acao: { tipo: "tipoLugar", nivel: "estado" } },
  { rotulo: "Uma região", acao: { tipo: "tipoLugar", nivel: "regiao" } },
  { rotulo: "Uma cidade", acao: { tipo: "tipoLugar", nivel: "municipio" } },
];

const perguntaOnde = (assunto: Assunto): MensagemBot =>
  opcoes(`Onde você quer avaliar ${assunto.tipo === "carreira" ? assunto.titulo : assunto.titulo.replace(/^um[a]? /, "")}?`, [
    { rotulo: "Brasil inteiro", acao: { tipo: "tipoLugar", nivel: "brasil" } },
    { rotulo: "Um estado", acao: { tipo: "tipoLugar", nivel: "estado" } },
    { rotulo: "Uma região", acao: { tipo: "tipoLugar", nivel: "regiao" } },
    { rotulo: "Uma cidade", acao: { tipo: "tipoLugar", nivel: "municipio" } },
  ]);

const TEMAS: Record<Assunto["tipo"], [string, Tema][]> = {
  carreira: [["Vale a pena no geral?", "geral"], ["Está contratando agora?", "agora"], ["Tem muita concorrência?", "concorrencia"]],
  negocio: [["Vale a pena abrir?", "geral"], ["Tem muita concorrência?", "concorrencia"], ["Como está o mercado agora?", "agora"]],
};

const perguntaTema = (assunto: Assunto, lugar: Lugar): MensagemBot =>
  opcoes(
    `O que você quer saber sobre ${assunto.titulo} ${noLugar(lugar)}?`,
    [
      ...TEMAS[assunto.tipo],
      // Ranking só faz sentido numa área com várias cidades.
      ...(lugar.nivel === "municipio" ? [] : [["Quais cidades mais contratam?", "ranking"] as [string, Tema]]),
    ].map(([rotulo, tema]) => ({ rotulo, acao: { tipo: "tema", tema } })),
  );

/** "da região Nordeste", "do estado de Minas Gerais", "do Brasil". */
function doLugar(lugar: Lugar): string {
  switch (lugar.nivel) {
    case "brasil":
      return "do Brasil";
    case "estado":
      return `do estado de ${lugar.nome}`;
    case "regiao":
      return `da região ${lugar.nome}`;
    default:
      return `perto de ${lugar.nome}`;
  }
}

const SOBRE =
  "Eu respondo três tipos de pergunta, sempre com dados oficiais:\n" +
  "• Profissão: se o emprego formal cresce ou cai, se o salário é bom e ganha da inflação, se o lugar é forte na área, " +
  "quantas pessoas se formam e onde estudar de graça (RAIS, CAGED, IBGE e INEP).\n" +
  "• Negócio: se o setor cresce, se já tem muita oferta para a população e quanto dinheiro circula no lugar (RAIS, CAGED e IBGE).\n" +
  "• Empresa pelo CNPJ: o mercado do setor dela na cidade dela (sem avaliar a empresa nem mostrar sócios).\n" +
  "Vale para uma cidade, um estado, uma região ou o Brasil inteiro. Os dados cobrem só o emprego com carteira assinada.";

const EXPLICACAO =
  "Como ler a resposta:\n" +
  "• O veredito (Boa aposta, Depende, Cuidado) soma pontos de regras fixas: cada motivo mostra o que contou.\n" +
  "• Os números são calculados pelo sistema com dados oficiais; a IA só escreve o texto, e o sistema confere cada número dele.\n" +
  "• Tendência: quanto o emprego formal cresceu ou caiu por ano (RAIS, até 2025), em taxa anual composta.\n" +
  "• Em \"Todos os números\", cada valor mostra a conta: numerador, denominador e os anos usados.\n" +
  "• Últimos 12 meses: contratações menos demissões no CAGED, o retrato mais recente.\n" +
  "• Concentração: se o lugar tem mais (ou menos) empregos na área que a média do Brasil.\n" +
  "• Confiança baixa: o lugar tem poucos empregos na área, então os números oscilam muito.";

// ---- Comparação entre dois lugares ----

/** "o Brasil", "o estado de Minas Gerais", "a região Sul", "Teresina (PI)". */
function comoSegundoLugar(lugar: Lugar): string {
  switch (lugar.nivel) {
    case "brasil":
      return "o Brasil";
    case "estado":
      return `o estado de ${lugar.nome}`;
    case "regiao":
      return `a região ${lugar.nome}`;
    default:
      return lugar.nome;
  }
}

/** O assunto e o lugar da conversa, para escrever "Compare Advogados na região Nordeste…". */
function assuntoNoLugar(c: ContextoConversa): string {
  const lugar = lugarDoContexto(c);
  const assunto = c.intencao === "carreira" ? c.ocupacao : c.setor;
  return `${assunto ?? "esse mercado"}${lugar ? ` ${noLugar(lugar)}` : ""}`;
}

function pedirComparacao(estado: EstadoFluxo, segundo: Lugar): Passo {
  const contexto = estado.contexto;
  if (!contexto) return { estado: { ...estado, comparando: false }, mensagens: [boasVindas()] };
  return {
    estado: { ...estado, comparando: false, ultimaPergunta: null },
    mensagens: [],
    pedido: {
      pergunta: `Compare ${assuntoNoLugar(contexto)} com ${comoSegundoLugar(segundo)}`,
      contexto,
      compararCom: { local: segundo.nome, nivelLocal: segundo.nivel, codigoLocal: segundo.codigo },
    },
  };
}

// ---- Perguntas montadas ----

export function montarPergunta(assunto: Assunto, lugar: Lugar, tema: Tema): string {
  const onde = noLugar(lugar);
  if (tema === "ranking") {
    return assunto.tipo === "carreira"
      ? `Quais cidades ${doLugar(lugar)} mais contratam ${assunto.titulo}?`
      : `Quais cidades ${doLugar(lugar)} mais contratam no ramo de ${assunto.nome.toLowerCase()}?`;
  }
  if (assunto.tipo === "carreira") {
    switch (tema) {
      case "agora":
        return `Está contratando ${assunto.titulo} ${onde} agora?`;
      case "concorrencia":
        return `Tem muita concorrência para ${assunto.titulo} ${onde}? Quantos se formam na área?`;
      default:
        return `Vale a pena trabalhar como ${assunto.titulo} ${onde}?`;
    }
  }
  switch (tema) {
    case "agora":
      return `Como está o mercado para abrir ${assunto.titulo} ${onde} agora?`;
    case "concorrencia":
      return `Tem muita concorrência para abrir ${assunto.titulo} ${onde}?`;
    default:
      return `Vale a pena abrir ${assunto.titulo} ${onde}?`;
  }
}

function contextoDe(assunto: Assunto, lugar: Lugar): ContextoConversa {
  const onde = { local: lugar.nome, nivelLocal: lugar.nivel, codigoLocal: lugar.codigo };
  return assunto.tipo === "carreira"
    ? { intencao: "carreira", ocupacao: assunto.nome, cboFamilia: assunto.cbo, ...onde }
    : { intencao: "negocio", setor: assunto.nome, cnaeClasse: assunto.cnae, ...onde };
}

/** O assunto da conversa a partir do que a API entendeu. Null quando não há profissão nem negócio. */
export function contextoDoEntendimento(e: Entendimento | null): ContextoConversa | null {
  if (!e || e.intencao === "fora_do_escopo") return null;
  if (e.intencao === "carreira" && !e.cboFamilia) return null;
  if (e.intencao === "negocio" && !e.cnaeClasse) return null;
  return {
    intencao: e.intencao,
    ocupacao: e.ocupacao, cboFamilia: e.cboFamilia, setor: e.setor, cnaeClasse: e.cnaeClasse,
    local: e.local, nivelLocal: e.nivelLocal, codigoLocal: e.codigoLocal,
  };
}

function assuntoDoContexto(c: ContextoConversa | null): Assunto | null {
  if (c?.intencao === "carreira" && c.cboFamilia) return assuntoDeProfissao(c.cboFamilia, c.ocupacao ?? "", c.ocupacao ?? "essa profissão");
  if (c?.intencao === "negocio" && c.cnaeClasse) return { tipo: "negocio", cnae: c.cnaeClasse, nome: c.setor ?? "", titulo: `um negócio de ${(c.setor ?? "").toLowerCase()}` };
  return null;
}

const lugarDoContexto = (c: ContextoConversa | null): Lugar | null =>
  c ? lugarDoEntendimento(c.nivelLocal ?? null, c.codigoLocal ?? null, c.local ?? null) : null;

// ---- Transições ----

function pedir(estado: EstadoFluxo, pergunta: string, contexto: ContextoConversa | null): Passo {
  return { estado: { ...estado, ultimaPergunta: pergunta }, mensagens: [], pedido: { pergunta, contexto } };
}

/** Pergunta escrita pela pessoa: vai com o contexto da última resposta. */
export function perguntaLivre(estado: EstadoFluxo, texto: string): Passo {
  return pedir({ ...estado, assunto: null, lugar: null }, texto, estado.contexto);
}

export function avancar(estado: EstadoFluxo, acao: Acao): Passo {
  switch (acao.tipo) {
    case "menu":
      return { estado: { ...estadoInicial }, mensagens: [boasVindas()] };
    case "carreira":
      return { estado: { ...estado, assunto: null }, mensagens: [perguntaProfissao(estado.lugar)] };
    case "negocio":
      return { estado: { ...estado, assunto: null }, mensagens: [perguntaNegocio(estado.lugar)] };
    case "cnpj":
      return {
        estado,
        mensagens: [{
          texto: "Qual é o CNPJ da empresa? Eu analiso o mercado do setor dela, na cidade dela. Não avalio a empresa em si nem mostro sócios.",
          interacao: { tipo: "cnpj" },
        }],
      };
    case "cnpjDigitado":
      return pedir(estado, `Como está o mercado do CNPJ ${acao.cnpj}?`, null);
    case "sobre":
      return { estado, mensagens: [opcoes(SOBRE, MENU.filter((o) => o.acao.tipo !== "sobre"))] };
    case "livre":
      return {
        estado,
        mensagens: [opcoes("Pode escrever sua pergunta na caixa aqui embaixo. Alguns exemplos:",
          EXEMPLOS.map((p) => ({ rotulo: p, acao: { tipo: "pergunta", pergunta: p } })))],
      };
    case "explicar":
      return {
        estado,
        mensagens: [opcoes(EXPLICACAO, [
          { rotulo: "Ver em outro lugar", acao: { tipo: "outroLugar" } },
          { rotulo: "Menu inicial", acao: { tipo: "menu" } },
        ])],
      };
    case "assunto": {
      const novo = { ...estado, assunto: acao.assunto };
      return { estado: novo, mensagens: [novo.lugar ? perguntaTema(acao.assunto, novo.lugar) : perguntaOnde(acao.assunto)] };
    }
    case "tipoLugar":
      if (acao.nivel === "brasil") return avancar(estado, { tipo: "lugar", lugar: BRASIL });
      if (acao.nivel === "estado")
        return { estado, mensagens: [opcoes("Qual estado?", ESTADOS.map((e) => ({ rotulo: e.nome, acao: { tipo: "lugar", lugar: e } })))] };
      if (acao.nivel === "regiao")
        return { estado, mensagens: [opcoes("Qual região?", REGIOES.map((r) => ({ rotulo: r.nome, acao: { tipo: "lugar", lugar: r } })))] };
      return {
        estado,
        mensagens: [{ texto: "Qual cidade? Escreva o nome:", interacao: { tipo: "busca", fonte: "municipios", dica: "Ex.: Juiz de Fora, Picos", sugestoes: [] } }],
      };
    case "lugar": {
      if (estado.comparando) return pedirComparacao(estado, acao.lugar);
      const novo = { ...estado, lugar: acao.lugar };
      return novo.assunto
        ? { estado: novo, mensagens: [perguntaTema(novo.assunto, acao.lugar)] }
        : { estado: novo, mensagens: [boasVindas()] };
    }
    case "tema":
      if (!estado.assunto || !estado.lugar) return { estado, mensagens: [boasVindas()] };
      return pedir(estado, montarPergunta(estado.assunto, estado.lugar, acao.tema), contextoDe(estado.assunto, estado.lugar));
    case "pergunta":
      return pedir(estado, acao.pergunta, estado.contexto);
    case "outroLugar": {
      const assunto = assuntoDoContexto(estado.contexto) ?? estado.assunto;
      if (!assunto) return { estado, mensagens: [boasVindas()] };
      return { estado: { ...estado, assunto, lugar: null }, mensagens: [perguntaOnde(assunto)] };
    }
    case "comparar":
      if (!estado.contexto) return { estado, mensagens: [boasVindas()] };
      return {
        estado: { ...estado, comparando: true },
        mensagens: [opcoes(`Comparar ${assuntoNoLugar(estado.contexto)} com qual lugar?`, LUGARES)],
      };
    case "compararBrasil":
      return pedirComparacao(estado, BRASIL);
    case "verLugar": {
      // Do ranking para a análise completa de uma cidade, com o mesmo assunto.
      const assunto = assuntoDoContexto(estado.contexto);
      if (!assunto || !estado.contexto) return { estado, mensagens: [boasVindas()] };
      const contexto = { ...estado.contexto, local: acao.lugar.nome, nivelLocal: acao.lugar.nivel, codigoLocal: acao.lugar.codigo };
      return pedir(estado, montarPergunta(assunto, acao.lugar, "geral"), contexto);
    }
    case "outroAssunto": {
      const lugar = lugarDoContexto(estado.contexto) ?? estado.lugar;
      const novo = { ...estado, assunto: null, lugar };
      return { estado: novo, mensagens: [acao.alvo === "carreira" ? perguntaProfissao(lugar) : perguntaNegocio(lugar)] };
    }
  }
}

/** Depois de cada resposta da API: guarda o contexto e sugere os próximos passos. */
export function depoisDaResposta(estado: EstadoFluxo, r: RespostaChat): Passo {
  const contexto = contextoDoEntendimento(r.entendimento) ?? estado.contexto;
  const novo: EstadoFluxo = { ...estado, assunto: null, lugar: null, contexto, comparando: false };

  if (r.ranking?.length && contexto) {
    const cidades: Opcao[] = r.ranking.slice(0, 5).map((c) => ({
      rotulo: `Ver ${c.municipio}`,
      acao: { tipo: "verLugar", lugar: { nivel: "municipio", codigo: c.codigoIbge, nome: c.municipio } },
    }));
    return {
      estado: novo,
      mensagens: [opcoes("Quer ver a análise completa de alguma cidade?", [
        ...cidades,
        { rotulo: "Ver a área inteira", acao: { tipo: "pergunta", pergunta: "E na área inteira, vale a pena?" } },
        { rotulo: "Menu inicial", acao: { tipo: "menu" } },
      ])],
    };
  }

  if (r.dadosSuficientes && contexto) {
    const lugar = lugarDoContexto(contexto);
    const onde = lugar ? ` ${noLugar(lugar)}` : " aqui";
    const lista: Opcao[] = [];
    if (lugar && lugar.nivel !== "brasil") lista.push({ rotulo: "Comparar com o Brasil", acao: { tipo: "compararBrasil" } });
    lista.push({ rotulo: "Comparar com outro lugar", acao: { tipo: "comparar" } });
    lista.push({ rotulo: "Ver em outro lugar", acao: { tipo: "outroLugar" } });
    if (contexto.intencao === "carreira") {
      lista.push({ rotulo: `Outra profissão${onde}`, acao: { tipo: "outroAssunto", alvo: "carreira" } });
      lista.push({ rotulo: `Abrir um negócio${onde}`, acao: { tipo: "outroAssunto", alvo: "negocio" } });
    } else {
      lista.push({ rotulo: `Outro negócio${onde}`, acao: { tipo: "outroAssunto", alvo: "negocio" } });
      lista.push({ rotulo: `Trabalhar numa profissão${onde}`, acao: { tipo: "outroAssunto", alvo: "carreira" } });
    }
    lista.push({ rotulo: "Entender os números", acao: { tipo: "explicar" } });
    lista.push({ rotulo: "Menu inicial", acao: { tipo: "menu" } });
    return { estado: novo, mensagens: [opcoes("Quer continuar? Você também pode escrever uma pergunta.", lista)] };
  }

  // Cidade com o mesmo nome em mais de um estado: um botão para cada uma.
  if (r.sugestao?.motivo.includes("mesmo nome") && r.sugestao.dadosDisponiveis.length > 0) {
    return {
      estado: novo,
      mensagens: [opcoes("Escolha a cidade:", r.sugestao.dadosDisponiveis.map((cidade) => ({
        rotulo: cidade,
        acao: { tipo: "pergunta", pergunta: comCidade(estado.ultimaPergunta ?? "", cidade) },
      })))],
    };
  }

  return {
    estado: novo,
    mensagens: [opcoes("Posso ajudar por um destes caminhos:", [
      { rotulo: "Avaliar uma profissão", acao: { tipo: "carreira" } },
      { rotulo: "Abrir um negócio", acao: { tipo: "negocio" } },
      { rotulo: "O que você sabe fazer?", acao: { tipo: "sobre" } },
    ])],
  };
}

/** "…em Bom Jesus?" + "Bom Jesus (PI)" → "…em Bom Jesus (PI)?". */
function comCidade(pergunta: string, cidade: string): string {
  const nome = cidade.replace(/\s*\([A-Z]{2}\)$/, "");
  const i = pergunta.toLowerCase().lastIndexOf(nome.toLowerCase());
  return i >= 0 ? pergunta.slice(0, i) + cidade + pergunta.slice(i + nome.length) : `${pergunta} (${cidade})`;
}
