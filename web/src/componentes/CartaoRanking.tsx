import type { RespostaChat } from "../tipos";

const numero = new Intl.NumberFormat("pt-BR");
const comSinal = (v: number) => (v > 0 ? `+${numero.format(v)}` : numero.format(v));

/** "Quais cidades mais contratam?": as cidades da área ordenadas pelas contratações com carteira (CAGED). */
export function CartaoRanking({ resposta }: { resposta: RespostaChat }) {
  const cidades = resposta.ranking!;
  return (
    <article className="w-full rounded-2xl border border-stone-200 bg-white p-4 shadow-sm sm:p-5 dark:border-stone-800 dark:bg-stone-900">
      <p className="leading-relaxed">{resposta.resposta}</p>

      <table className="mt-4 w-full text-sm">
        <thead>
          <tr className="text-left text-xs text-stone-500 dark:text-stone-400">
            <th className="pb-1 font-medium">#</th>
            <th className="pb-1 font-medium">Cidade</th>
            <th className="pb-1 text-right font-medium">Contratações</th>
            <th className="pb-1 text-right font-medium">Desligamentos</th>
            <th className="pb-1 text-right font-medium">Saldo</th>
          </tr>
        </thead>
        <tbody>
          {cidades.map((c, i) => (
            <tr key={c.codigoIbge} className="border-t border-stone-100 dark:border-stone-800">
              <td className="py-1.5 pr-2 text-stone-500">{i + 1}</td>
              <td className="py-1.5 pr-2">{c.municipio}</td>
              <td className="py-1.5 text-right tabular-nums">{numero.format(c.admissoes)}</td>
              <td className="py-1.5 text-right tabular-nums">{numero.format(c.desligamentos)}</td>
              <td className={`py-1.5 text-right tabular-nums ${c.saldo < 0 ? "text-red-700 dark:text-red-300" : ""}`}>{comSinal(c.saldo)}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <details className="mt-3 text-sm text-stone-600 dark:text-stone-400">
        <summary className="cursor-pointer font-semibold text-stone-900 dark:text-stone-100">Fontes e avisos</summary>
        <ul className="mt-2 list-disc space-y-1 pl-5">
          {resposta.fontes.map((f) => (
            <li key={f.nome}>
              {f.nome} — {f.periodo}
            </li>
          ))}
          {resposta.avisos.map((a) => (
            <li key={a}>{a}</li>
          ))}
        </ul>
      </details>
      <p className="mt-3 text-xs text-stone-400 dark:text-stone-500">Lista e texto montados pelo próprio sistema, sem IA.</p>
    </article>
  );
}
