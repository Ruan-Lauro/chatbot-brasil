// Estados e regiões com os códigos do IBGE (os mesmos de Models/Geografia.cs).

export interface Lugar {
  nivel: "brasil" | "estado" | "regiao" | "municipio";
  codigo: string;
  /** Como aparece na tela: "Brasil", "Minas Gerais", "Nordeste", "Juiz de Fora (MG)". */
  nome: string;
}

export const BRASIL: Lugar = { nivel: "brasil", codigo: "", nome: "Brasil" };

export const REGIOES: Lugar[] = [
  { nivel: "regiao", codigo: "1", nome: "Norte" },
  { nivel: "regiao", codigo: "2", nome: "Nordeste" },
  { nivel: "regiao", codigo: "3", nome: "Sudeste" },
  { nivel: "regiao", codigo: "4", nome: "Sul" },
  { nivel: "regiao", codigo: "5", nome: "Centro-Oeste" },
];

const estados: [string, string, string][] = [
  ["12", "AC", "Acre"], ["27", "AL", "Alagoas"], ["16", "AP", "Amapá"], ["13", "AM", "Amazonas"],
  ["29", "BA", "Bahia"], ["23", "CE", "Ceará"], ["53", "DF", "Distrito Federal"], ["32", "ES", "Espírito Santo"],
  ["52", "GO", "Goiás"], ["21", "MA", "Maranhão"], ["51", "MT", "Mato Grosso"], ["50", "MS", "Mato Grosso do Sul"],
  ["31", "MG", "Minas Gerais"], ["15", "PA", "Pará"], ["25", "PB", "Paraíba"], ["41", "PR", "Paraná"],
  ["26", "PE", "Pernambuco"], ["22", "PI", "Piauí"], ["33", "RJ", "Rio de Janeiro"], ["24", "RN", "Rio Grande do Norte"],
  ["43", "RS", "Rio Grande do Sul"], ["11", "RO", "Rondônia"], ["14", "RR", "Roraima"], ["42", "SC", "Santa Catarina"],
  ["35", "SP", "São Paulo"], ["28", "SE", "Sergipe"], ["17", "TO", "Tocantins"],
];

export const ESTADOS: (Lugar & { sigla: string })[] = estados.map(([codigo, sigla, nome]) => ({
  nivel: "estado",
  codigo,
  sigla,
  nome,
}));

/**
 * O lugar escrito dentro de uma pergunta. Estado vai como "estado de São Paulo" (sem o "estado",
 * São Paulo e Rio de Janeiro são lidos como a cidade) e região como "região Sul".
 */
export function noLugar(lugar: Lugar): string {
  switch (lugar.nivel) {
    case "brasil":
      return "no Brasil";
    case "estado":
      return `no estado de ${lugar.nome}`;
    case "regiao":
      return `na região ${lugar.nome}`;
    default:
      return `em ${lugar.nome}`;
  }
}

/** O lugar de uma resposta da API (entendimento) no formato da tela. */
export function lugarDoEntendimento(nivel: string | null, codigo: string | null, nome: string | null): Lugar | null {
  if (!nivel) return null;
  if (nivel === "brasil") return BRASIL;
  if (nivel === "estado") return ESTADOS.find((e) => e.codigo === codigo || e.sigla === nome) ?? null;
  if (nivel === "regiao") return REGIOES.find((r) => r.codigo === codigo || r.nome === nome) ?? null;
  return codigo && nome ? { nivel: "municipio", codigo, nome } : null;
}
