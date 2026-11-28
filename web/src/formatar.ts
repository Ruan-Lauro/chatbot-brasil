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
      return `${inteiro.format(valor)} empregos`;
    case "índice":
      return `${numero.format(valor)} (média = 100)`;
    default:
      return `${numero.format(valor)} ${unidade}`;
  }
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
