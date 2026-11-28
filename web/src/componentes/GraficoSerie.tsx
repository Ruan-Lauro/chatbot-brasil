import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import type { Serie } from "../tipos";
import { formatarEixo, formatarValor } from "../formatar";

/** Uma série ano a ano (empregos ou salário) num gráfico de linha. */
export function GraficoSerie({ serie, lugar }: { serie: Serie; lugar: string | null }) {
  const primeiro = serie.pontos[0];
  const ultimo = serie.pontos[serie.pontos.length - 1];
  const descricao =
    `${serie.nome}: de ${formatarValor(primeiro.valor, serie.unidade)} em ${primeiro.ano} ` +
    `para ${formatarValor(ultimo.valor, serie.unidade)} em ${ultimo.ano}`;

  return (
    <figure className="rounded-xl bg-stone-50 p-3 dark:bg-stone-950">
      <figcaption className="mb-2 text-xs font-semibold">
        {serie.nome}
        {lugar && <span className="font-normal text-stone-500 dark:text-stone-400"> — {lugar}</span>}
      </figcaption>
      <div className="h-40" role="img" aria-label={descricao}>
        <ResponsiveContainer width="100%" height="100%" initialDimension={{ width: 320, height: 160 }}>
          <LineChart data={serie.pontos} margin={{ top: 4, right: 8, bottom: 0, left: 0 }}>
            <CartesianGrid vertical={false} stroke="currentColor" strokeOpacity={0.1} />
            <XAxis dataKey="ano" tick={{ fontSize: 11, fill: "currentColor" }} tickLine={false} axisLine={false} />
            <YAxis
              width={serie.unidade === "R$" ? 64 : 48}
              tick={{ fontSize: 11, fill: "currentColor" }}
              tickLine={false}
              axisLine={false}
              tickFormatter={(v: number) => formatarEixo(v, serie.unidade)}
              domain={["auto", "auto"]}
            />
            <Tooltip
              formatter={(v: number) => [formatarValor(v, serie.unidade), serie.nome]}
              labelFormatter={(ano) => `Ano ${ano}`}
              contentStyle={{ borderRadius: 8, fontSize: 12 }}
            />
            <Line type="monotone" dataKey="valor" stroke="#2a8f76" strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
          </LineChart>
        </ResponsiveContainer>
      </div>
    </figure>
  );
}
