import { lazy, Suspense } from "react";
import type { RespostaChat, Serie } from "../tipos";
import { formatarIndicador, formatarValor } from "../formatar";

// A biblioteca de gráficos é a maior parte do JavaScript: só é baixada quando aparece o primeiro gráfico.
const GraficoSerie = lazy(() => import("./GraficoSerie").then((m) => ({ default: m.GraficoSerie })));

const CORES_SELO = {
  verde: "bg-emerald-100 text-emerald-800 dark:bg-emerald-950 dark:text-emerald-300",
  amarelo: "bg-amber-100 text-amber-800 dark:bg-amber-950 dark:text-amber-300",
  vermelho: "bg-red-100 text-red-800 dark:bg-red-950 dark:text-red-300",
} as const;

const CONFIANCA = { alta: "confiança alta", media: "confiança média", baixa: "confiança baixa" } as const;

/** A resposta de uma análise: veredito, texto, motivos, gráficos, números, fontes e avisos. */
export function CartaoAnalise({ resposta }: { resposta: RespostaChat }) {
  const { veredito, entendimento } = resposta;
  const series = (resposta.series ?? []).filter((s: Serie) => s.pontos.length >= 2);
  const numeros = resposta.indicadores.filter((i) => i.valor !== null && i.status === "ok");

  return (
    <article className="w-full rounded-2xl border border-stone-200 bg-white p-4 shadow-sm sm:p-5 dark:border-stone-800 dark:bg-stone-900">
      {veredito && (
        <div className="mb-3 flex flex-wrap items-center gap-2">
          <span className={`rounded-full px-3 py-1 text-sm font-semibold ${CORES_SELO[veredito.nivel]}`}>{veredito.rotulo}</span>
          <span className="text-xs text-stone-500 dark:text-stone-400">
            {veredito.pontos > 0 ? "+" : ""}
            {veredito.pontos} pontos · {CONFIANCA[veredito.confianca]}
          </span>
        </div>
      )}

      <p className="leading-relaxed whitespace-pre-line">{resposta.resposta}</p>

      {entendimento && (entendimento.ocupacao || entendimento.setor) && (
        <p className="mt-2 text-xs text-stone-500 dark:text-stone-400">
          Entendi: {entendimento.ocupacao ?? entendimento.setor}
          {entendimento.cboFamilia && ` (CBO ${entendimento.cboFamilia})`}
          {entendimento.cnaeClasse && ` (CNAE ${entendimento.cnaeClasse})`}
          {entendimento.local && ` · ${entendimento.local}`}
        </p>
      )}

      {veredito && veredito.motivos.length > 0 && (
        <section className="mt-4">
          <h3 className="mb-2 text-sm font-semibold">Por quê</h3>
          <ul className="space-y-1.5 text-sm">
            {veredito.motivos.map((m) => (
              <li key={m} className="flex gap-2">
                <span aria-hidden className="mt-2 size-1.5 shrink-0 rounded-full bg-marca-500" />
                <span>{m}</span>
              </li>
            ))}
          </ul>
        </section>
      )}

      {series.length > 0 && (
        <section className="mt-4 grid gap-3 sm:grid-cols-2">
          <Suspense fallback={<div className="h-48 animate-pulse rounded-xl bg-stone-100 sm:col-span-2 dark:bg-stone-800" />}>
            {series.map((s) => (
              <GraficoSerie key={s.nome} serie={s} lugar={entendimento?.local ?? null} />
            ))}
          </Suspense>
        </section>
      )}

      {series.length > 0 && (
        <details className="mt-3 text-sm">
          <summary className="cursor-pointer font-semibold">Valores ano a ano</summary>
          <table className="mt-2 w-full">
            <thead>
              <tr className="text-left text-xs text-stone-500 dark:text-stone-400">
                <th className="pb-1 font-medium">Ano</th>
                {series.map((s) => (
                  <th key={s.nome} className="pb-1 text-right font-medium">{s.nome}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {series[0].pontos.map((p) => (
                <tr key={p.ano} className="border-t border-stone-100 dark:border-stone-800">
                  <td className="py-1">{p.ano}</td>
                  {series.map((s) => {
                    const ponto = s.pontos.find((x) => x.ano === p.ano);
                    return (
                      <td key={s.nome} className="py-1 text-right tabular-nums">
                        {ponto ? formatarValor(ponto.valor, s.unidade) : "—"}
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      )}

      {numeros.length > 0 && (
        <details className="mt-4 text-sm">
          <summary className="cursor-pointer font-semibold">Todos os números</summary>
          <table className="mt-2 w-full">
            <tbody>
              {numeros.map((i) => (
                <tr key={i.codigo} className="border-t border-stone-100 dark:border-stone-800">
                  <td className="py-1.5 pr-3 align-top">
                    {i.nome}
                    {i.calculo && <span className="block text-xs text-stone-500 dark:text-stone-400">Conta: {i.calculo}</span>}
                  </td>
                  <td className="py-1.5 text-right whitespace-nowrap tabular-nums">{formatarIndicador({ codigo: i.codigo, valor: i.valor!, unidade: i.unidade })}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      )}

      {(resposta.fontes.length > 0 || resposta.avisos.length > 0) && (
        <details className="mt-3 text-sm text-stone-600 dark:text-stone-400">
          <summary className="cursor-pointer font-semibold text-stone-900 dark:text-stone-100">Fontes e avisos</summary>
          <ul className="mt-2 list-disc space-y-1 pl-5">
            {resposta.fontes.map((f) => (
              <li key={f.nome}>
                {f.nome} — {f.periodo}
              </li>
            ))}
          </ul>
          <ul className="mt-2 list-disc space-y-1 pl-5">
            {resposta.avisos.map((a) => (
              <li key={a}>{a}</li>
            ))}
          </ul>
        </details>
      )}

      {veredito && (
        <p className="mt-3 text-xs text-stone-400 dark:text-stone-500">
          {resposta.textoGeradoPorIa
            ? `Texto escrito por IA (${resposta.modelo}); os números foram calculados e conferidos pelo sistema.`
            : "Texto montado pelo próprio sistema, sem IA."}
        </p>
      )}
    </article>
  );
}
