import { useEffect, useState, type FormEvent } from "react";
import { buscarMunicipios, buscarOcupacoes, buscarSetores } from "../api";
import { assuntoDeNegocio, assuntoDeProfissao, type Interacao, type Opcao } from "../conversa/fluxo";
import { mascararCnpj } from "../formatar";

const estiloOpcao =
  "rounded-full border border-marca-500/40 bg-white px-3.5 py-1.5 text-sm text-marca-700 transition " +
  "hover:border-marca-600 hover:bg-marca-50 disabled:cursor-not-allowed disabled:opacity-50 " +
  "dark:border-marca-500/50 dark:bg-stone-900 dark:text-marca-100 dark:hover:bg-stone-800";

interface Props {
  interacao: Interacao;
  ativa: boolean;
  onEscolher: (opcao: Opcao) => void;
}

/** O que a pessoa pode fazer em resposta a uma mensagem do robô: botões, busca ou CNPJ. */
export function Interacoes({ interacao, ativa, onEscolher }: Props) {
  if (!ativa) return null; // só a última mensagem do robô aceita resposta
  if (interacao.tipo === "opcoes") return <ListaOpcoes opcoes={interacao.opcoes} onEscolher={onEscolher} />;
  if (interacao.tipo === "cnpj") return <CampoCnpj onEscolher={onEscolher} />;
  return <Busca interacao={interacao} onEscolher={onEscolher} />;
}

function ListaOpcoes({ opcoes, onEscolher }: { opcoes: Opcao[]; onEscolher: (o: Opcao) => void }) {
  return (
    <div className="mt-2 flex flex-wrap gap-2">
      {opcoes.map((o) => (
        <button key={o.rotulo} type="button" className={estiloOpcao} onClick={() => onEscolher(o)}>
          {o.rotulo}
        </button>
      ))}
    </div>
  );
}

/** Autocompletar com a busca da API (profissões, negócios ou cidades) e sugestões prontas. */
function Busca({ interacao, onEscolher }: { interacao: Extract<Interacao, { tipo: "busca" }>; onEscolher: (o: Opcao) => void }) {
  const [termo, setTermo] = useState("");
  const [resultados, setResultados] = useState<Opcao[]>([]);
  const [buscando, setBuscando] = useState(false);

  useEffect(() => {
    if (termo.trim().length < 2) {
      setResultados([]);
      return;
    }
    let cancelado = false;
    setBuscando(true);
    const espera = setTimeout(async () => {
      const opcoes = await buscarOpcoes(interacao.fonte, termo);
      if (!cancelado) {
        setResultados(opcoes);
        setBuscando(false);
      }
    }, 250);
    return () => {
      cancelado = true;
      clearTimeout(espera);
    };
  }, [termo, interacao.fonte]);

  return (
    <div className="mt-2 w-full max-w-md">
      <input
        type="search"
        autoFocus
        value={termo}
        onChange={(e) => setTermo(e.target.value)}
        placeholder={interacao.dica}
        aria-label={interacao.dica}
        className="w-full rounded-xl border border-stone-300 bg-white px-3 py-2 text-sm outline-none focus:border-marca-500 focus:ring-2 focus:ring-marca-500/20 dark:border-stone-700 dark:bg-stone-900"
      />
      {termo.trim().length >= 2 && (
        <ul className="mt-1 max-h-64 overflow-y-auto rounded-xl border border-stone-200 bg-white text-sm shadow-sm dark:border-stone-800 dark:bg-stone-900">
          {buscando && resultados.length === 0 && <li className="px-3 py-2 text-stone-500">Buscando…</li>}
          {!buscando && resultados.length === 0 && (
            <li className="px-3 py-2 text-stone-500">Nada encontrado. Tente outro nome.</li>
          )}
          {resultados.map((o) => (
            <li key={o.rotulo}>
              <button
                type="button"
                className="w-full px-3 py-2 text-left hover:bg-marca-50 dark:hover:bg-stone-800"
                onClick={() => onEscolher(o)}
              >
                {o.rotulo}
              </button>
            </li>
          ))}
        </ul>
      )}
      {interacao.sugestoes.length > 0 && <ListaOpcoes opcoes={interacao.sugestoes} onEscolher={onEscolher} />}
    </div>
  );
}

async function buscarOpcoes(fonte: "ocupacoes" | "setores" | "municipios", termo: string): Promise<Opcao[]> {
  if (fonte === "ocupacoes") {
    const lista = await buscarOcupacoes(termo);
    return unicos(lista.map((o) => ({
      rotulo: o.tituloEncontrado === o.nome ? o.nome : `${o.tituloEncontrado} (${o.nome})`,
      acao: { tipo: "assunto", assunto: assuntoDeProfissao(o.cboFamilia, o.nome, o.tituloEncontrado) },
    })));
  }
  if (fonte === "setores") {
    const lista = await buscarSetores(termo);
    return unicos(lista.map((s) => ({
      rotulo: s.tituloEncontrado === s.nome ? s.nome : `${s.tituloEncontrado} (${s.nome})`,
      acao: { tipo: "assunto", assunto: assuntoDeNegocio(s.cnaeClasse, s.nome, s.tituloEncontrado) },
    })));
  }
  const lista = await buscarMunicipios(termo);
  return lista.map((m) => {
    const nome = `${m.nome} (${m.uf})`;
    return { rotulo: nome, acao: { tipo: "lugar", lugar: { nivel: "municipio", codigo: m.codigo, nome } } };
  });
}

const unicos = (opcoes: Opcao[]) => opcoes.filter((o, i) => opcoes.findIndex((x) => x.rotulo === o.rotulo) === i);

function CampoCnpj({ onEscolher }: { onEscolher: (o: Opcao) => void }) {
  const [cnpj, setCnpj] = useState("");
  const completo = cnpj.replace(/\D/g, "").length === 14;

  function enviar(e: FormEvent) {
    e.preventDefault();
    if (completo) onEscolher({ rotulo: cnpj, acao: { tipo: "cnpjDigitado", cnpj } });
  }

  return (
    <form onSubmit={enviar} className="mt-2 flex w-full max-w-md gap-2">
      <input
        autoFocus
        inputMode="numeric"
        value={cnpj}
        onChange={(e) => setCnpj(mascararCnpj(e.target.value))}
        placeholder="00.000.000/0000-00"
        aria-label="CNPJ da empresa"
        className="min-w-0 flex-1 rounded-xl border border-stone-300 bg-white px-3 py-2 text-sm tabular-nums outline-none focus:border-marca-500 focus:ring-2 focus:ring-marca-500/20 dark:border-stone-700 dark:bg-stone-900"
      />
      <button type="submit" disabled={!completo} className={estiloOpcao}>
        Analisar
      </button>
    </form>
  );
}
