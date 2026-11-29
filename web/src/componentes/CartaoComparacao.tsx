import type { Indicador, LugarComparado, RespostaChat } from "../tipos";
import { formatarIndicador } from "../formatar";

const CORES_SELO = {
  verde: "bg-emerald-100 text-emerald-800 dark:bg-emerald-950 dark:text-emerald-300",
  amarelo: "bg-amber-100 text-amber-800 dark:bg-amber-950 dark:text-amber-300",
  vermelho: "bg-red-100 text-red-800 dark:bg-red-950 dark:text-red-300",
} as const;

const CONFIANCA = { alta: "confiança alta", media: "confiança média", baixa: "confiança baixa" } as const;

/** As linhas da tabela: o mesmo indicador nos dois lugares. */
const LINHAS: [string, string][] = [
  ["crescimento_anual_emprego", "Crescimento do emprego por ano"],
  ["saldo_12_meses", "Saldo dos últimos 12 meses"],
  ["empregos_formais", "Empregos formais"],
  ["salario_medio", "Salário médio mensal"],
  ["salario_vs_media_cidade", "Salário vs. média do lugar (média = 100)"],
  ["crescimento_real_salario", "Ganho do salário acima da inflação, por ano"],
  ["quociente_locacional", "Concentração vs. Brasil (Brasil = 1)"],
  ["estabelecimentos", "Estabelecimentos do ramo"],
  ["habitantes_por_estabelecimento", "Habitantes por estabelecimento"],
  ["pessoas_por_estabelecimento", "Pessoas por estabelecimento (com donos)"],
  ["habitantes_por_emprego", "Habitantes por emprego no setor"],
  ["pib_per_capita", "PIB por habitante"],
  ["formados_por_100_empregos", "Formados por ano a cada 100 empregos"],
];

const valor = (lugar: LugarComparado, codigo: string): Indicador | undefined =>
  lugar.indicadores.find((i) => i.codigo === codigo && i.valor !== null && i.status === "ok");

/** Dois lugares lado a lado: a conclusão (calculada pelo sistema), os vereditos e os números. */
export function CartaoComparacao({ resposta }: { resposta: RespostaChat }) {
  const [a, b] = resposta.comparacao!;
  const linhas = LINHAS.filter(([codigo]) => valor(a, codigo) || valor(b, codigo));

  return (
    <article className="w-full rounded-2xl border border-stone-200 bg-white p-4 shadow-sm sm:p-5 dark:border-stone-800 dark:bg-stone-900">
      <p className="leading-relaxed whitespace-pre-line">{resposta.resposta}</p>

      <div className="mt-4 grid grid-cols-2 gap-3">
        {[a, b].map((l) => (
          <div key={l.local.nome} className="rounded-xl bg-stone-50 p-3 dark:bg-stone-950">
            <h3 className="text-sm font-semibold">{l.local.nome}</h3>
            {l.veredito ? (
              <>
                <span className={`mt-2 inline-block rounded-full px-3 py-1 text-sm font-semibold ${CORES_SELO[l.veredito.nivel]}`}>
                  {l.veredito.rotulo}
                </span>
                <p className="mt-1 text-xs text-stone-500 dark:text-stone-400">
                  {l.veredito.pontos > 0 ? "+" : ""}
                  {l.veredito.pontos} pontos · {CONFIANCA[l.veredito.confianca]}
                </p>
              </>
            ) : (
              <p className="mt-2 text-sm text-stone-500">Sem dados suficientes</p>
            )}
          </div>
        ))}
      </div>

      {linhas.length > 0 && (
        <table className="mt-4 w-full text-sm">
          <thead>
            <tr className="text-left text-xs text-stone-500 dark:text-stone-400">
              <th className="pb-1 font-medium" />
              <th className="pb-1 text-right font-medium">{a.local.nome}</th>
              <th className="pb-1 text-right font-medium">{b.local.nome}</th>
            </tr>
          </thead>
          <tbody>
            {linhas.map(([codigo, rotulo]) => (
              <tr key={codigo} className="border-t border-stone-100 dark:border-stone-800">
                <td className="py-1.5 pr-3 align-top">{rotulo}</td>
                {[a, b].map((l) => {
                  const i = valor(l, codigo);
                  return (
                    <td key={l.local.nome} title={i?.nome} className="py-1.5 pl-2 text-right whitespace-nowrap tabular-nums">
                      {i ? formatarIndicador({ codigo, valor: i.valor!, unidade: i.unidade }) : "—"}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      )}

      <details className="mt-3 text-sm">
        <summary className="cursor-pointer font-semibold">Motivos de cada lugar</summary>
        {[a, b].map((l) => (
          <div key={l.local.nome} className="mt-2">
            <p className="font-medium">{l.local.nome}</p>
            <ul className="mt-1 list-disc space-y-1 pl-5 text-stone-700 dark:text-stone-300">
              {(l.veredito?.motivos ?? ["Sem dados suficientes nesse lugar."]).map((m) => (
                <li key={m}>{m}</li>
              ))}
            </ul>
          </div>
        ))}
      </details>

      {(resposta.fontes.length > 0 || resposta.avisos.length > 0) && (
        <details className="mt-3 text-sm text-stone-600 dark:text-stone-400">
          <summary className="cursor-pointer font-semibold text-stone-900 dark:text-stone-100">Fontes e avisos</summary>
          <ul className="mt-2 list-disc space-y-1 pl-5">
            {resposta.fontes.map((f) => (
              <li key={f.nome}>
                {f.nome} — {f.periodo}
              </li>
            ))}
            {resposta.avisos.map((av) => (
              <li key={av}>{av}</li>
            ))}
          </ul>
        </details>
      )}

      <p className="mt-3 text-xs text-stone-400 dark:text-stone-500">
        A conclusão é calculada pelo sistema, pelos pontos do veredito de cada lugar.{" "}
        {resposta.textoGeradoPorIa ? `Texto escrito por IA (${resposta.modelo}).` : "Texto montado pelo próprio sistema, sem IA."}
      </p>
    </article>
  );
}
