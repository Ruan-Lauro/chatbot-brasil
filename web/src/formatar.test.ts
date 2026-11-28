import { describe, expect, it } from "vitest";
import { formatarValor, mascararCnpj } from "./formatar";

const semEspacoDuro = (t: string) => t.replace(/\u00a0/g, " ");

describe("formatarValor", () => {
  it.each([
    [3448.52, "R$", "R$ 3.448,52"],
    [51478, "R$", "R$ 51.478"],
    [4.9, "%", "4,9%"],
    [5958, "vínculos", "5.958 empregos"],
    [112.6, "índice", "112,6 (média = 100)"],
    [76.7, "formados", "76,7 formados"],
  ])("%d %s → %s", (valor, unidade, esperado) => {
    expect(semEspacoDuro(formatarValor(valor, unidade))).toBe(esperado);
  });
});

describe("mascararCnpj", () => {
  it("formata enquanto digita", () => {
    expect(mascararCnpj("00000000000191")).toBe("00.000.000/0001-91");
    expect(mascararCnpj("1122233")).toBe("11.222.33");
    expect(mascararCnpj("ab11.222.333/0001-8199")).toBe("11.222.333/0001-81");
  });
});
