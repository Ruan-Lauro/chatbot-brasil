// Tela do chat "Vale a pena?": envia a pergunta ao POST /api/v1/chat e mostra o resultado.
// Todo texto vindo da API entra com textContent (nunca innerHTML), para não executar nada.
"use strict";

const formulario = document.getElementById("formulario");
const campo = document.getElementById("campo-pergunta");
const botao = document.getElementById("botao-perguntar");
const carregando = document.getElementById("carregando");
const tempoEspera = document.getElementById("tempo-espera");
const respostas = document.getElementById("respostas");
const modelo = document.getElementById("modelo-resposta");

const numero = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });
const inteiro = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 0 });
const dinheiro = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

document.querySelectorAll(".exemplo").forEach(b =>
  b.addEventListener("click", () => { campo.value = b.textContent; campo.focus(); }));

campo.addEventListener("keydown", e => {
  if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); formulario.requestSubmit(); }
});

formulario.addEventListener("submit", async e => {
  e.preventDefault();
  const pergunta = campo.value.trim();
  if (pergunta.length < 5) return;

  botao.disabled = true;
  carregando.hidden = false;
  const inicio = Date.now();
  const relogio = setInterval(() => {
    const s = Math.round((Date.now() - inicio) / 1000);
    tempoEspera.textContent = s <= 50
      ? `${s} s — com a IA local, a resposta leva perto de 45 segundos.`
      : `${s} s — está demorando mais que o normal (a primeira pergunta carrega o modelo na memória).`;
  }, 1000);

  try {
    const r = await fetch("/api/v1/chat", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ pergunta }),
    });
    if (r.ok) {
      mostrar(pergunta, await r.json());
    } else {
      mostrarErro(pergunta, await mensagemDeErro(r));
    }
  } catch {
    mostrarErro(pergunta, "Não consegui falar com o servidor. Confira se a API está rodando.");
  } finally {
    clearInterval(relogio);
    botao.disabled = false;
    carregando.hidden = true;
    tempoEspera.textContent = "A IA entende a pergunta, o sistema calcula os números e a IA explica o resultado.";
  }
});

async function mensagemDeErro(r) {
  if (r.status === 429) return "Você fez muitas perguntas nesta hora. Espere um pouco e tente de novo.";
  try {
    const p = await r.json();
    if (p.errors) return Object.values(p.errors).flat().join(" ");
    return p.detail || p.title || `Erro ${r.status}.`;
  } catch {
    return `Erro ${r.status}.`;
  }
}

function novoCartao(pergunta) {
  const cartao = modelo.content.firstElementChild.cloneNode(true);
  cartao.querySelector(".pergunta-feita").textContent = `“${pergunta}”`;
  respostas.prepend(cartao);
  return cartao;
}

function mostrarErro(pergunta, mensagem) {
  const c = novoCartao(pergunta);
  c.classList.add("erro");
  c.querySelector(".veredito").remove();
  c.querySelector(".texto-resposta").textContent = mensagem;
  ["entendimento", "origem-texto"].forEach(n => c.querySelector("." + n).remove());
  c.querySelectorAll(".bloco").forEach(b => b.remove());
}

function mostrar(pergunta, d) {
  const c = novoCartao(pergunta);

  // Veredito
  const veredito = c.querySelector(".veredito");
  if (d.veredito) {
    const selo = c.querySelector(".selo");
    selo.textContent = d.veredito.rotulo;
    selo.classList.add(d.veredito.nivel);
    c.querySelector(".detalhe-veredito").textContent =
      `${d.veredito.pontos > 0 ? "+" : ""}${d.veredito.pontos} pontos · confiança ${d.veredito.confianca}`;
  } else {
    veredito.remove();
  }

  c.querySelector(".texto-resposta").textContent = d.resposta;
  c.querySelector(".entendimento").textContent = descreverEntendimento(d.entendimento);

  // Motivos
  preencherLista(c, ".motivos", ".motivos-bloco", d.veredito?.motivos ?? []);

  // Gráficos
  const series = (d.series ?? []).filter(s => s.pontos.length >= 2);
  if (series.length && window.Chart) {
    const area = c.querySelector(".graficos");
    const lugar = d.entendimento?.local;
    series.forEach(s => desenharGrafico(area, s, lugar));
  } else {
    c.querySelector(".graficos-bloco").remove();
  }

  // Sugestão (quando faltam dados)
  if (d.sugestao) {
    preencherLista(c, ".sugestao-lista", ".sugestao-bloco", d.sugestao.dadosDisponiveis ?? []);
    const p = c.querySelector(".sugestao-modelo");
    p.append("Modelo de pergunta: ");
    const usar = document.createElement("button");
    usar.type = "button";
    usar.textContent = d.sugestao.modeloPergunta;
    usar.addEventListener("click", () => { campo.value = d.sugestao.modeloPergunta; campo.focus(); });
    p.append(usar);
  } else {
    c.querySelector(".sugestao-bloco").remove();
  }

  // Todos os números
  const corpo = c.querySelector(".indicadores tbody");
  const indicadores = (d.indicadores ?? []).filter(i => i.valor !== null && i.status === "ok");
  indicadores.forEach(i => {
    const tr = corpo.insertRow();
    tr.insertCell().textContent = i.nome;
    tr.insertCell().textContent = formatar(i.valor, i.unidade);
  });
  if (!indicadores.length) c.querySelector(".indicadores-bloco").remove();

  // Fontes e avisos
  const fontes = c.querySelector(".fontes");
  (d.fontes ?? []).forEach(f => item(fontes, `${f.nome} — ${f.periodo}`));
  const avisos = c.querySelector(".avisos");
  (d.avisos ?? []).forEach(a => item(avisos, a));

  c.querySelector(".origem-texto").textContent = d.textoGeradoPorIa
    ? `Texto escrito por IA (${d.modelo}) a partir dos números calculados; os números do texto foram conferidos pelo sistema.`
    : "Texto montado pelo próprio sistema, sem IA.";

  c.scrollIntoView({ behavior: "smooth", block: "start" });
}

function descreverEntendimento(e) {
  if (!e) return "";
  const partes = [];
  if (e.ocupacao) partes.push(`profissão: ${e.ocupacao}${e.cboFamilia ? ` (CBO ${e.cboFamilia})` : ""}`);
  if (e.setor) partes.push(`negócio: ${e.setor}${e.cnaeClasse ? ` (CNAE ${e.cnaeClasse})` : ""}`);
  if (e.local) partes.push(`lugar: ${e.local}`);
  return partes.length ? `Entendi — ${partes.join(" · ")}` : "";
}

function preencherLista(cartao, seletorLista, seletorBloco, itens) {
  if (!itens.length) { cartao.querySelector(seletorBloco).remove(); return; }
  const lista = cartao.querySelector(seletorLista);
  itens.forEach(t => item(lista, t));
}

function item(lista, texto) {
  const li = document.createElement("li");
  li.textContent = texto;
  lista.append(li);
}

function formatar(valor, unidade) {
  switch (unidade) {
    case "R$": return dinheiro.format(valor);
    case "%": return `${numero.format(valor)}%`;
    case "vínculos": return `${inteiro.format(valor)} empregos`;
    case "índice": return `${numero.format(valor)} (média = 100)`;
    default: return `${numero.format(valor)} ${unidade}`;
  }
}

function desenharGrafico(area, serie, lugar) {
  const caixa = document.createElement("div");
  caixa.className = "grafico";
  const titulo = document.createElement("h3");
  titulo.textContent = lugar ? `${serie.nome} — ${lugar}` : serie.nome;
  const tela = document.createElement("div");
  tela.className = "grafico-area";
  const canvas = document.createElement("canvas");
  canvas.setAttribute("role", "img");
  canvas.setAttribute("aria-label", `${serie.nome}: de ${formatar(serie.pontos[0].valor, serie.unidade)} em ${serie.pontos[0].ano} ` +
    `para ${formatar(serie.pontos.at(-1).valor, serie.unidade)} em ${serie.pontos.at(-1).ano}`);
  tela.append(canvas);
  caixa.append(titulo, tela);
  area.append(caixa);

  const estilo = getComputedStyle(document.documentElement);
  const cor = estilo.getPropertyValue("--linha-grafico").trim();
  const texto = estilo.getPropertyValue("--texto-suave").trim();
  const borda = estilo.getPropertyValue("--borda").trim();

  new Chart(canvas, {
    type: "line",
    data: {
      labels: serie.pontos.map(p => p.ano),
      datasets: [{ data: serie.pontos.map(p => p.valor), borderColor: cor, backgroundColor: cor, tension: 0.25, pointRadius: 3 }],
    },
    options: {
      maintainAspectRatio: false,
      plugins: {
        legend: { display: false },
        tooltip: { callbacks: { label: ctx => formatar(ctx.parsed.y, serie.unidade) } },
      },
      scales: {
        x: { ticks: { color: texto }, grid: { display: false } },
        y: {
          ticks: { color: texto, callback: v => serie.unidade === "R$" ? dinheiro.format(v).replace(",00", "") : inteiro.format(v) },
          grid: { color: borda },
        },
      },
    },
  });
}
