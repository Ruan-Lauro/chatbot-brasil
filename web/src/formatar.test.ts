import { describe, expect, it } from "vitest";
import { formatarIndicador, formatarValor, mascararCnpj } from "./formatar";

const semEspacoDuro = (t: string) => t.replace(/\u00a0/g, " ");

describe("formatarValor", () => {
  it.each([
    [3448.52, "R$", "R$ 3.448,52"],
    [51478, "R$", "R$ 51.478"],
    [4.9, "%", "4,9%"],
    [5958, "vínculos", "5.958 empregos"],
    [112.6, "índice", "112,6"], // o nome do indicador já diz a base ("média = 100" ou "Brasil = 1")
    [1, "vínculos", "1 emprego"],
    [76.7, "formados", "76,7 formados"],
  ])("%d %s → %s", (valor, unidade, esperado) => {
    expect(semEspacoDuro(formatarValor(valor, unidade))).toBe(esperado);
  });
});

describe("formatarIndicador", () => {
  it("saldo dos últimos 12 meses tem sinal", () => {
    expect(formatarIndicador({ codigo: "saldo_12_meses", valor: 30, unidade: "vínculos" })).toBe("+30 empregos");
    expect(formatarIndicador({ codigo: "saldo_12_meses", valor: -1, unidade: "vínculos" })).toBe("-1 emprego");
    expect(formatarIndicador({ codigo: "empregos_formais", valor: 9, unidade: "vínculos" })).toBe("9 empregos");
  });
});

describe("mascararCnpj", () => {
  it("formata enquanto digita", () => {
    expect(mascararCnpj("00000000000191")).toBe("00.000.000/0001-91");
    expect(mascararCnpj("1122233")).toBe("11.222.33");
    expect(mascararCnpj("ab11.222.333/0001-8199")).toBe("11.222.333/0001-81");
  });
});
