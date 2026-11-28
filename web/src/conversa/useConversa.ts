import { useCallback, useRef, useState } from "react";
import { perguntar } from "../api";
import type { RespostaChat } from "../tipos";
import {
  avancar,
  boasVindas,
  depoisDaResposta,
  estadoInicial,
  perguntaLivre,
  type EstadoFluxo,
  type Interacao,
  type Opcao,
  type Passo,
} from "./fluxo";

export type Mensagem =
  | { id: number; autor: "pessoa"; texto: string }
  | { id: number; autor: "bot"; texto: string; interacao?: Interacao }
  | { id: number; autor: "analise"; resposta: RespostaChat }
  | { id: number; autor: "erro"; texto: string };

type NovaMensagem = Mensagem extends infer M ? (M extends Mensagem ? Omit<M, "id"> : never) : never;

/** Estado da conversa na tela: mensagens, fluxo guiado e a espera pela API. */
export function useConversa() {
  const proximoId = useRef(1);
  const fluxo = useRef<EstadoFluxo>(estadoInicial);
  const [mensagens, setMensagens] = useState<Mensagem[]>(() => [{ id: 0, autor: "bot", ...boasVindas() }]);
  const [carregando, setCarregando] = useState(false);

  const adicionar = useCallback((...novas: NovaMensagem[]) => {
    setMensagens((atuais) => [...atuais, ...novas.map((m) => ({ ...m, id: proximoId.current++ }) as Mensagem)]);
  }, []);

  const executar = useCallback(
    async (passo: Passo) => {
      fluxo.current = passo.estado;
      adicionar(...passo.mensagens.map((m) => ({ autor: "bot" as const, ...m })));
      if (!passo.pedido) return;

      setCarregando(true);
      const resultado = await perguntar(passo.pedido.pergunta, passo.pedido.contexto, passo.pedido.compararCom);
      setCarregando(false);

      if (!resultado.ok) {
        adicionar({ autor: "erro", texto: resultado.erro });
        const menu = avancar(fluxo.current, { tipo: "menu" });
        adicionar({ autor: "bot", texto: "Quer tentar por outro caminho?", interacao: menu.mensagens[0].interacao });
        return;
      }

      const depois = depoisDaResposta(fluxo.current, resultado.resposta);
      fluxo.current = depois.estado;
      adicionar({ autor: "analise", resposta: resultado.resposta }, ...depois.mensagens.map((m) => ({ autor: "bot" as const, ...m })));
    },
    [adicionar],
  );

  /** Clique numa opção pronta (ou escolha na busca): aparece como fala da pessoa. */
  const escolher = useCallback(
    (opcao: Opcao) => {
      if (carregando) return;
      adicionar({ autor: "pessoa", texto: opcao.rotulo });
      void executar(avancar(fluxo.current, opcao.acao));
    },
    [adicionar, carregando, executar],
  );

  /** Pergunta escrita: vai com o contexto da última resposta. */
  const escrever = useCallback(
    (texto: string) => {
      const pergunta = texto.trim();
      if (carregando || pergunta.length < 5) return;
      adicionar({ autor: "pessoa", texto: pergunta });
      void executar(perguntaLivre(fluxo.current, pergunta));
    },
    [adicionar, carregando, executar],
  );

  const recomecar = useCallback(() => {
    if (carregando) return;
    fluxo.current = estadoInicial;
    setMensagens([{ id: proximoId.current++, autor: "bot", ...boasVindas() }]);
  }, [carregando]);

  return { mensagens, carregando, escolher, escrever, recomecar, contexto: fluxo.current.contexto };
}
