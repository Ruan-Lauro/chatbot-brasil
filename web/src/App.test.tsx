import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import App from "./App";
import type { RespostaChat } from "./tipos";

const analiseJf: RespostaChat = {
  resposta: "Sim, parece uma boa aposta. Nos últimos 12 meses houve saldo de +80.",
  dadosSuficientes: true,
  entendimento: {
    intencao: "carreira", ocupacao: "Técnicos e auxiliares de enfermagem", cboFamilia: "3222",
    municipio: "Juiz de Fora (MG)", codigoMunicipio: "3136702", anos: 5,
    local: "Juiz de Fora (MG)", nivelLocal: "municipio", setor: null, cnaeClasse: null, codigoLocal: "3136702",
  },
  veredito: { nivel: "verde", rotulo: "Boa aposta", pontos: 4, confianca: "alta", motivos: ["Empregos crescendo 4,9% ao ano em Juiz de Fora (MG)."] },
  indicadores: [{ codigo: "empregos_formais", nome: "Empregos formais em Juiz de Fora (MG) (2025)", valor: 5958, unidade: "vínculos", status: "ok", interpretacao: null, fonte: "RAIS", pontos: null }],
  fontes: [{ nome: "RAIS (Ministério do Trabalho) via DataViva", periodo: "2020–2025", consultadoEm: "2026-11-28T00:00:00Z", doCache: true }],
  avisos: ["A RAIS conta só empregos formais."],
  sugestao: null,
  textoGeradoPorIa: true,
  modelo: "Ollama/qwen3.5:4b",
  series: [{ nome: "Empregos formais", unidade: "vínculos", pontos: [{ ano: 2024, valor: 5500 }, { ano: 2025, valor: 5958 }] }],
};

const corpos: unknown[] = [];

function responder(dados: unknown, status = 200) {
  return Promise.resolve(new Response(JSON.stringify(dados), { status, headers: { "Content-Type": "application/json" } }));
}

beforeEach(() => {
  corpos.length = 0;
  vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
    if (url.startsWith("/api/v1/municipios")) return responder([{ codigo: "3136702", nome: "Juiz de Fora", uf: "MG" }]);
    if (url === "/api/v1/chat") {
      corpos.push(JSON.parse(String(init?.body)));
      return responder(analiseJf);
    }
    return responder([]);
  }));
});

afterEach(() => vi.unstubAllGlobals());

describe("chat guiado", () => {
  it("começa explicando o que faz e com os caminhos", () => {
    render(<App />);

    expect(screen.getByText(/dados oficiais do emprego formal/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Avaliar uma profissão" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Mercado de uma empresa (CNPJ)" })).toBeInTheDocument();
  });

  it("leva da profissão ao lugar e ao tema, e manda os códigos no contexto", async () => {
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.click(screen.getByRole("button", { name: "Avaliar uma profissão" }));
    await usuario.click(screen.getByRole("button", { name: "Técnico de enfermagem" }));
    await usuario.click(screen.getByRole("button", { name: "Uma cidade" }));
    await usuario.type(screen.getByRole("searchbox"), "Juiz");
    await usuario.click(await screen.findByRole("button", { name: "Juiz de Fora (MG)" }));
    await usuario.click(screen.getByRole("button", { name: "Está contratando agora?" }));

    expect(await screen.findByText("Boa aposta")).toBeInTheDocument();
    expect(corpos[0]).toEqual({
      pergunta: "Está contratando técnico de enfermagem em Juiz de Fora (MG) agora?",
      contexto: {
        intencao: "carreira", ocupacao: "Técnicos e auxiliares de enfermagem", cboFamilia: "3222",
        local: "Juiz de Fora (MG)", nivelLocal: "municipio", codigoLocal: "3136702",
      },
    });
    // As escolhas aparecem como falas da pessoa, e o robô sugere os próximos passos.
    expect(screen.getByText("Técnico de enfermagem")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Comparar com o Brasil" })).toBeInTheDocument();
  });

  it("a pergunta escrita depois de uma resposta vai com o contexto da conversa", async () => {
    const usuario = userEvent.setup();
    render(<App />);
    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "Vale a pena ser técnico de enfermagem em Juiz de Fora?{Enter}");
    await screen.findByText("Boa aposta");

    expect(screen.getByText(/Conversando sobre/)).toHaveTextContent("Técnicos e auxiliares de enfermagem");
    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "E em Teresina?{Enter}");

    await vi.waitFor(() => expect(corpos).toHaveLength(2));
    expect(corpos[0]).toEqual({ pergunta: "Vale a pena ser técnico de enfermagem em Juiz de Fora?" });
    expect(corpos[1]).toMatchObject({ pergunta: "E em Teresina?", contexto: { cboFamilia: "3222", codigoLocal: "3136702" } });
  });

  it("só a última mensagem do robô tem botões ativos", async () => {
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.click(screen.getByRole("button", { name: "Abrir um negócio" }));

    expect(screen.queryByRole("button", { name: "Avaliar uma profissão" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Padaria" })).toBeInTheDocument();
  });

  it("erro da API aparece na conversa com um caminho para seguir", async () => {
    vi.stubGlobal("fetch", vi.fn(() => responder({ status: 429 }, 429)));
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "Vale a pena ser advogado?{Enter}");

    expect(await screen.findByRole("alert")).toHaveTextContent("muitas perguntas nesta hora");
    expect(within(screen.getByRole("main")).getByRole("button", { name: "Avaliar uma profissão" })).toBeInTheDocument();
  });

  it("comparação mostra os dois lugares lado a lado", async () => {
    const lugar = (nome: string, codigo: string, nivel: "verde" | "amarelo", pontos: number, saldo: number) => ({
      local: { nivel: "municipio" as const, codigo, nome },
      dadosSuficientes: true,
      veredito: { nivel, rotulo: nivel === "verde" ? "Boa aposta" : "Depende", pontos, confianca: "media" as const, motivos: [`Motivo de ${nome}`] },
      indicadores: [{ codigo: "saldo_12_meses", nome: "Saldo", valor: saldo, unidade: "vínculos", status: "ok", interpretacao: null, fonte: "CAGED", pontos: null }],
      series: [],
    });
    vi.stubGlobal("fetch", vi.fn(() => responder({
      ...analiseJf, veredito: null, resposta: "Teresina (PI) parece melhor que Picos (PI).",
      comparacao: [lugar("Picos (PI)", "2208007", "amarelo", 1, 30), lugar("Teresina (PI)", "2211001", "verde", 3, -1)],
    })));
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "Compare Picos e Teresina{Enter}");

    expect(await screen.findByText("Teresina (PI) parece melhor que Picos (PI).")).toBeInTheDocument();
    expect(screen.getByText("Boa aposta")).toBeInTheDocument();
    expect(screen.getByText("+30 empregos")).toBeInTheDocument();
    expect(screen.getByText("-1 emprego")).toBeInTheDocument();
  });

  it("ranking mostra a tabela de cidades e a conta dos indicadores aparece em todos os números", async () => {
    vi.stubGlobal("fetch", vi.fn(() => responder({
      ...analiseJf, veredito: null, resposta: "Nos últimos 12 meses, as cidades do Nordeste que mais contrataram…",
      ranking: [{ municipio: "Recife (PE)", codigoIbge: "2611606", admissoes: 2100, desligamentos: 1900, saldo: 200 }],
    })));
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "Quais cidades do Nordeste mais contratam em TI?{Enter}");

    const tabela = await screen.findByRole("table");
    expect(within(tabela).getByText("Recife (PE)")).toBeInTheDocument();
    expect(within(tabela).getByText("+200")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Ver Recife (PE)" })).toBeInTheDocument();
  });

  it("todos os números mostram a conta de cada indicador e os valores ano a ano", async () => {
    vi.stubGlobal("fetch", vi.fn(() => responder({
      ...analiseJf,
      indicadores: [{ ...analiseJf.indicadores[0], calculo: "15.361 formados em 2024 ÷ 35.884 empregos formais em 2024 × 100" }],
    })));
    const usuario = userEvent.setup();
    render(<App />);

    await usuario.type(screen.getByRole("textbox", { name: "Sua pergunta" }), "Vale a pena ser analista de TI no Nordeste?{Enter}");

    expect(await screen.findByText("Conta: 15.361 formados em 2024 ÷ 35.884 empregos formais em 2024 × 100")).toBeInTheDocument();
    expect(screen.getByText("Valores ano a ano")).toBeInTheDocument();
  });
});
