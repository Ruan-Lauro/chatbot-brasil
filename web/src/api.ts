import type {
  ContextoConversa,
  LugarConversa,
  MunicipioEncontrado,
  OcupacaoEncontrada,
  RespostaChat,
  SetorEncontrado,
} from "./tipos";

export type ResultadoPergunta = { ok: true; resposta: RespostaChat } | { ok: false; erro: string };

/** POST /api/v1/chat. Erros viram uma mensagem em português para mostrar na conversa. */
export async function perguntar(
  pergunta: string,
  contexto: ContextoConversa | null,
  compararCom?: LugarConversa,
): Promise<ResultadoPergunta> {
  let r: Response;
  try {
    r = await fetch("/api/v1/chat", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ pergunta, ...(contexto && { contexto }), ...(compararCom && { compararCom }) }),
    });
  } catch {
    return { ok: false, erro: "Não consegui falar com o servidor. Confira se a API está rodando." };
  }

  if (r.ok) return { ok: true, resposta: (await r.json()) as RespostaChat };
  return { ok: false, erro: await mensagemDeErro(r) };
}

async function mensagemDeErro(r: Response): Promise<string> {
  if (r.status === 429) return "Você fez muitas perguntas nesta hora. Espere um pouco e tente de novo.";
  try {
    const p = await r.json();
    if (p.errors) return Object.values(p.errors as Record<string, string[]>).flat().join(" ");
    return p.detail ?? p.title ?? `Erro ${r.status}.`;
  } catch {
    return `Erro ${r.status}.`;
  }
}

async function buscar<T>(rota: string, termo: string): Promise<T[]> {
  if (termo.trim().length < 2) return [];
  try {
    const r = await fetch(`/api/v1/${rota}?busca=${encodeURIComponent(termo.trim())}`);
    return r.ok ? ((await r.json()) as T[]) : [];
  } catch {
    return [];
  }
}

export const buscarOcupacoes = (termo: string) => buscar<OcupacaoEncontrada>("ocupacoes", termo);
export const buscarSetores = (termo: string) => buscar<SetorEncontrado>("setores", termo);
export const buscarMunicipios = (termo: string) => buscar<MunicipioEncontrado>("municipios", termo);
