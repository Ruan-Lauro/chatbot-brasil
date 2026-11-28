const numero = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });
const inteiro = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 0 });
const dinheiro = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
const dinheiroInteiro = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL", maximumFractionDigits: 0 });

/** Valor de um indicador ou ponto de série, conforme a unidade que vem da API. */
export function formatarValor(valor: number, unidade: string): string {
  switch (unidade) {
    case "R$":
      return Math.abs(valor) >= 10_000 ? dinheiroInteiro.format(valor) : dinheiro.format(valor);
    case "%":
      return `${numero.format(valor)}%`;
    case "vínculos":
      return `${inteiro.format(valor)} ${Math.abs(valor) === 1 ? "emprego" : "empregos"}`;
    case "índice":
      return numero.format(valor); // o nome do indicador já diz a base ("média = 100" ou "Brasil = 1")
    default:
      return `${numero.format(valor)} ${unidade}`;
  }
}

/** Valor de um indicador: o saldo dos últimos 12 meses leva sinal ("+30 empregos"). */
export function formatarIndicador(i: { codigo: string; valor: number; unidade: string }): string {
  const texto = formatarValor(i.valor, i.unidade);
  return i.codigo === "saldo_12_meses" && i.valor > 0 ? `+${texto}` : texto;
}

/** Eixo dos gráficos: curto, sem centavos. */
export function formatarEixo(valor: number, unidade: string): string {
  return unidade === "R$" ? dinheiroInteiro.format(valor) : inteiro.format(valor);
}

/** "00000000000191" ou parcial → "00.000.000/0001-91" enquanto digita. */
export function mascararCnpj(texto: string): string {
  const d = texto.replace(/\D/g, "").slice(0, 14);
  return d
    .replace(/^(\d{2})(\d)/, "$1.$2")
    .replace(/^(\d{2})\.(\d{3})(\d)/, "$1.$2.$3")
    .replace(/\.(\d{3})(\d)/, ".$1/$2")
    .replace(/(\d{4})(\d)/, "$1-$2");
}
