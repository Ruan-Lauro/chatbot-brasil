// Formato do JSON da API (DTOs do C# em camelCase).

export type NivelLocal = "municipio" | "estado" | "regiao" | "brasil";
export type NivelVeredito = "verde" | "amarelo" | "vermelho";

export interface Entendimento {
  intencao: "carreira" | "negocio" | "fora_do_escopo";
  ocupacao: string | null;
  cboFamilia: string | null;
  municipio: string | null;
  codigoMunicipio: string | null;
  anos: number;
  local: string | null;
  nivelLocal: NivelLocal | null;
  setor: string | null;
  cnaeClasse: string | null;
  codigoLocal: string | null;
}

export interface Veredito {
  nivel: NivelVeredito;
  rotulo: string;
  pontos: number;
  confianca: "alta" | "media" | "baixa";
  motivos: string[];
}

export interface Indicador {
  codigo: string;
  nome: string;
  valor: number | null;
  unidade: string;
  status: string;
  interpretacao: string | null;
  fonte: string;
  pontos: number | null;
  /** A conta, com numerador, denominador e anos. */
  calculo?: string | null;
}

export interface Serie {
  nome: string;
  unidade: string;
  pontos: { ano: number; valor: number }[];
}

export interface Fonte {
  nome: string;
  periodo: string;
  consultadoEm: string;
  doCache: boolean;
}

export interface Sugestao {
  motivo: string;
  dadosDisponiveis: string[];
  modeloPergunta: string;
}

export interface RespostaChat {
  resposta: string;
  dadosSuficientes: boolean;
  entendimento: Entendimento | null;
  veredito: Veredito | null;
  indicadores: Indicador[];
  fontes: Fonte[];
  avisos: string[];
  sugestao: Sugestao | null;
  textoGeradoPorIa: boolean;
  modelo: string | null;
  series: Serie[] | null;
  /** Quando a pergunta compara dois lugares: o veredito e os números de cada um. */
  comparacao?: LugarComparado[] | null;
  /** Quando a pergunta pede "quais cidades mais contratam". */
  ranking?: CidadeRanking[] | null;
}

export interface CidadeRanking {
  municipio: string;
  codigoIbge: string;
  admissoes: number;
  desligamentos: number;
  saldo: number;
}

export interface LugarComparado {
  local: { nivel: NivelLocal; codigo: string; nome: string };
  dadosSuficientes: boolean;
  veredito: Veredito | null;
  indicadores: Indicador[];
  series: Serie[];
}

/** Segundo lugar de uma comparação (ChatRequest.CompararCom no C#). */
export interface LugarConversa {
  local: string;
  nivelLocal: NivelLocal;
  codigoLocal: string;
}

/** O assunto da conversa, mandado junto com cada pergunta (ChatRequest.Contexto no C#). */
export interface ContextoConversa {
  intencao: "carreira" | "negocio";
  ocupacao?: string | null;
  cboFamilia?: string | null;
  setor?: string | null;
  cnaeClasse?: string | null;
  local?: string | null;
  nivelLocal?: NivelLocal | null;
  codigoLocal?: string | null;
}

export interface OcupacaoEncontrada {
  cboFamilia: string;
  nome: string;
  tituloEncontrado: string;
}

export interface SetorEncontrado {
  cnaeClasse: string;
  nome: string;
  tituloEncontrado: string;
}

export interface MunicipioEncontrado {
  codigo: string;
  nome: string;
  uf: string;
}
