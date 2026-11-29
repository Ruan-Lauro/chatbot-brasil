import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from "react";
import { useConversa, type Mensagem } from "./conversa/useConversa";
import { CartaoAnalise } from "./componentes/CartaoAnalise";
import { CartaoComparacao } from "./componentes/CartaoComparacao";
import { CartaoRanking } from "./componentes/CartaoRanking";
import { Interacoes } from "./componentes/Interacoes";
import type { Opcao } from "./conversa/fluxo";

export default function App() {
  const { mensagens, carregando, escolher, escrever, recomecar, contexto } = useConversa();
  const fim = useRef<HTMLDivElement>(null);
  const ultimaDoBot = [...mensagens].reverse().find((m) => m.autor === "bot")?.id;

  useEffect(() => {
    fim.current?.scrollIntoView({ behavior: "smooth", block: "end" });
  }, [mensagens, carregando]);

  return (
    <div className="flex h-full flex-col">
      <header className="border-b border-stone-200 bg-white/80 backdrop-blur dark:border-stone-800 dark:bg-stone-900/80">
        <div className="mx-auto flex max-w-3xl items-center gap-3 px-4 py-3">
          <Logo />
          <div className="min-w-0 flex-1">
            <h1 className="text-lg leading-tight font-bold text-marca-700 dark:text-marca-100">Vale a pena?</h1>
            <p className="truncate text-xs text-stone-500 dark:text-stone-400">
              Profissões e negócios no Brasil, com dados oficiais (RAIS, CAGED, IBGE e INEP)
            </p>
          </div>
          <button
            type="button"
            onClick={recomecar}
            disabled={carregando}
            className="rounded-lg px-3 py-1.5 text-sm text-stone-600 hover:bg-stone-100 disabled:opacity-50 dark:text-stone-300 dark:hover:bg-stone-800"
          >
            Nova conversa
          </button>
        </div>
      </header>

      <main className="flex-1 overflow-y-auto" aria-live="polite">
        <div className="mx-auto flex max-w-3xl flex-col gap-4 px-4 py-6">
          {mensagens.map((m) => (
            <MensagemNaTela key={m.id} mensagem={m} ativa={!carregando && m.id === ultimaDoBot} onEscolher={escolher} />
          ))}
          {carregando && <Digitando />}
          <div ref={fim} />
        </div>
      </main>

      <Compositor carregando={carregando} onEnviar={escrever} assunto={contexto?.ocupacao ?? contexto?.setor ?? null} />
    </div>
  );
}

function MensagemNaTela({ mensagem, ativa, onEscolher }: { mensagem: Mensagem; ativa: boolean; onEscolher: (o: Opcao) => void }) {
  switch (mensagem.autor) {
    case "pessoa":
      return (
        <div className="flex justify-end">
          <p className="max-w-[85%] rounded-2xl rounded-br-md bg-marca-600 px-4 py-2 text-white">{mensagem.texto}</p>
        </div>
      );
    case "bot":
      return (
        <div className="flex gap-3">
          <Logo pequeno />
          <div className="min-w-0 flex-1">
            <p className="w-fit max-w-full rounded-2xl rounded-tl-md bg-white px-4 py-2 whitespace-pre-line shadow-sm dark:bg-stone-900">
              {mensagem.texto}
            </p>
            {mensagem.interacao && <Interacoes interacao={mensagem.interacao} ativa={ativa} onEscolher={onEscolher} />}
          </div>
        </div>
      );
    case "analise":
      return (
        <div className="flex gap-3">
          <Logo pequeno />
          <div className="min-w-0 flex-1">
            {mensagem.resposta.ranking?.length ? (
              <CartaoRanking resposta={mensagem.resposta} />
            ) : mensagem.resposta.comparacao?.length === 2 ? (
              <CartaoComparacao resposta={mensagem.resposta} />
            ) : (
              <CartaoAnalise resposta={mensagem.resposta} />
            )}
          </div>
        </div>
      );
    case "erro":
      return (
        <div className="flex gap-3">
          <Logo pequeno />
          <p role="alert" className="rounded-2xl rounded-tl-md border border-red-200 bg-red-50 px-4 py-2 text-red-800 dark:border-red-900 dark:bg-red-950 dark:text-red-200">
            {mensagem.texto}
          </p>
        </div>
      );
  }
}

/** "Digitando…" com o tempo de espera: a IA local leva perto de um minuto. */
function Digitando() {
  const [segundos, setSegundos] = useState(0);
  useEffect(() => {
    const relogio = setInterval(() => setSegundos((s) => s + 1), 1000);
    return () => clearInterval(relogio);
  }, []);

  return (
    <div className="flex gap-3" role="status">
      <Logo pequeno />
      <div className="rounded-2xl rounded-tl-md bg-white px-4 py-3 shadow-sm dark:bg-stone-900">
        <div className="flex items-center gap-1.5" aria-hidden>
          {[0, 1, 2].map((i) => (
            <span key={i} className="size-2 animate-bounce rounded-full bg-marca-500" style={{ animationDelay: `${i * 150}ms` }} />
          ))}
        </div>
        <p className="mt-1.5 text-xs text-stone-500 dark:text-stone-400">
          Analisando os dados… {segundos} s
          {segundos > 20 && " — com a IA local, a resposta leva perto de um minuto."}
        </p>
      </div>
    </div>
  );
}

function Compositor({ carregando, onEnviar, assunto }: { carregando: boolean; onEnviar: (t: string) => void; assunto: string | null }) {
  const [texto, setTexto] = useState("");

  function enviar(e?: FormEvent) {
    e?.preventDefault();
    if (carregando || texto.trim().length < 5) return;
    onEnviar(texto);
    setTexto("");
  }

  function teclas(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      enviar();
    }
  }

  return (
    <footer className="border-t border-stone-200 bg-white dark:border-stone-800 dark:bg-stone-900">
      <form onSubmit={enviar} className="mx-auto max-w-3xl px-4 pt-3 pb-2">
        {assunto && (
          <p className="mb-1.5 text-xs text-stone-500 dark:text-stone-400">
            Conversando sobre <strong className="font-medium text-stone-700 dark:text-stone-300">{assunto}</strong> — pode
            continuar, ex.: "e em Teresina?"
          </p>
        )}
        <div className="flex items-end gap-2">
          <textarea
            value={texto}
            onChange={(e) => setTexto(e.target.value)}
            onKeyDown={teclas}
            rows={1}
            maxLength={500}
            placeholder="Escreva sua pergunta…"
            aria-label="Sua pergunta"
            className="max-h-40 min-h-11 flex-1 resize-none rounded-xl border border-stone-300 bg-stone-50 px-3 py-2.5 outline-none focus:border-marca-500 focus:ring-2 focus:ring-marca-500/20 dark:border-stone-700 dark:bg-stone-950"
          />
          <button
            type="submit"
            disabled={carregando || texto.trim().length < 5}
            className="h-11 rounded-xl bg-marca-600 px-4 font-semibold text-white transition hover:bg-marca-700 disabled:cursor-not-allowed disabled:opacity-50"
          >
            Enviar
          </button>
        </div>
        <p className="mt-2 text-center text-[11px] text-stone-400 dark:text-stone-500">
          Análise educativa com dados públicos; não é recomendação profissional, financeira ou de investimento.{" "}
          <a href="/swagger" className="underline hover:text-marca-600">API</a>
        </p>
      </form>
    </footer>
  );
}

function Logo({ pequeno = false }: { pequeno?: boolean }) {
  const tamanho = pequeno ? "size-8" : "size-9";
  return (
    <span className={`${tamanho} grid shrink-0 place-items-center rounded-xl bg-marca-600`} aria-hidden>
      <svg viewBox="0 0 32 32" className="size-5">
        <path d="M8 21l6-6 4 4 7-8" stroke="white" strokeWidth="3" fill="none" strokeLinecap="round" strokeLinejoin="round" />
      </svg>
    </span>
  );
}
