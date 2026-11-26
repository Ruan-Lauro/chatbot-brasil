using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using static Chatbot.Api.Services.Analise.CalculadoraIndicadores;

namespace Chatbot.Api.Services.Analise;

/// <summary>Contrato comum dos avaliadores (carreira hoje; setor/negócio na Fase 4).</summary>
public interface IAvaliador<in TDados>
{
    Avaliacao Avaliar(TDados dados);
}

/// <summary>Tudo que o avaliador de carreira precisa, já buscado nas fontes.</summary>
public sealed record DadosCarreira(
    Ocupacao Ocupacao,
    Municipio Municipio,
    int Anos,
    SerieEmprego? Local,
    SerieEmprego? Estado,
    SerieEmprego? Brasil,
    SerieEmprego? TotalLocal,
    SerieEmprego? TotalBrasil,
    SerieTemporal? Ipca,
    string FonteRais,
    string? FonteIpca,
    ResultadoFonte<DadosFormacao>? Formacao = null)
{
    /// <summary>A ocupação tem curso superior correspondente (senão, a formação não entra na nota).</summary>
    public bool TemCursoSuperior => Formacao is not null;
}

/// <summary>Limites usados nas regras. Ficam num lugar só para ajustar e testar com facilidade.</summary>
public sealed class RegrasCarreira
{
    /// <summary>Abaixo disto, os números da cidade oscilam demais: usamos a tendência do estado.</summary>
    public int VolumeMinimoLocal { get; init; } = 50;

    /// <summary>Crescimento do emprego (% ao ano) acima do qual a tendência vale +2.</summary>
    public decimal CrescimentoForte { get; init; } = 3.0m;

    /// <summary>Salário em relação à média da cidade (média = 100).</summary>
    public decimal SalarioAlto { get; init; } = 120m;
    public decimal SalarioBaixo { get; init; } = 80m;

    /// <summary>Ganho real do salário (% ao ano, acima da inflação).</summary>
    public decimal GanhoRealBom { get; init; } = 1.0m;
    public decimal PerdaRealRuim { get; init; } = -1.0m;

    /// <summary>Quociente locacional: polo da profissão ou profissão rara na cidade.</summary>
    public decimal QuocientePolo { get; init; } = 1.2m;
    public decimal QuocienteRaro { get; init; } = 0.5m;

    /// <summary>Pontos mínimos para verde; abaixo de zero é vermelho.</summary>
    public int PontosVerde { get; init; } = 3;

    /// <summary>
    /// Salto: um único ano com variação de pelo menos este tamanho (0,40 = 40%) que explica
    /// boa parte do período. Nesse caso os pontos usam o ritmo típico (mediana dos anos).
    /// </summary>
    public decimal SaltoMinimoEmprego { get; init; } = 0.40m;

    /// <summary>Para salário real, 20% num ano já é fora da curva (ex.: novo piso salarial).</summary>
    public decimal SaltoMinimoSalario { get; init; } = 0.20m;

    /// <summary>Fração da variação do período que o ano do salto precisa explicar.</summary>
    public decimal ParticipacaoMinimaSalto { get; init; } = 0.5m;

    /// <summary>
    /// Formados por 100 empregos no estado, em relação ao Brasil na mesma profissão (Brasil = 1).
    /// Comparar com o próprio Brasil neutraliza profissões com muito trabalho autônomo (fora da
    /// RAIS), como Direito e Arquitetura, que teriam razão alta em qualquer lugar.
    /// A partir deste valor: muita concorrência de recém-formados (−1).
    /// </summary>
    public decimal FormadosAcimaDoBrasil { get; init; } = 1.5m;

    /// <summary>Até este valor: pouca concorrência de recém-formados (+1).</summary>
    public decimal FormadosAbaixoDoBrasil { get; init; } = 0.67m;

    /// <summary>
    /// Acima disto (formados por 100 empregos formais no Brasil), a profissão forma muito mais gente
    /// do que há de vagas com carteira: vira alerta no motivo, sem pontos extras.
    /// </summary>
    public decimal FormadosMuitosNoBrasil { get; init; } = 50m;
}

/// <summary>
/// "Vale a pena trabalhar nessa profissão nessa cidade?" Regras determinísticas e explicáveis:
/// cada indicador soma ou tira pontos, e cada ponto vira uma frase em <see cref="Veredito.Motivos"/>.
/// </summary>
public sealed class AvaliadorCarreira(RegrasCarreira regras) : IAvaliador<DadosCarreira>
{

    public Avaliacao Avaliar(DadosCarreira d)
    {
        var avisos = new List<string> { Mapeamento.AvisoRais };

        if (d.Local is null || d.Local.Vinculos.Vazia)
        {
            return new Avaliacao(false, null, [], avisos,
                $"A RAIS não registra empregos formais de {d.Ocupacao.Nome.ToLowerInvariant()} em {d.Municipio.NomeCompleto}.");
        }

        var localVinculos = d.Local.Vinculos.Recorte(d.Anos);
        var ultimoAno = localVinculos.Ultimo!.Ano;
        var volumeLocal = localVinculos.Ultimo.Valor;
        var poucosEmpregos = volumeLocal < regras.VolumeMinimoLocal;

        // Base da tendência: a cidade, ou o estado quando a cidade tem poucos empregos.
        var (baseTendencia, nomeBase) = poucosEmpregos && d.Estado is not null
            ? (d.Estado, d.Municipio.Uf)
            : (d.Local, d.Municipio.NomeCompleto);
        if (poucosEmpregos)
        {
            avisos.Add($"{d.Municipio.NomeCompleto} tem poucos empregos formais nessa ocupação ({Formatar.Numero(volumeLocal)}). " +
                       $"Por isso a tendência considerada é a de {nomeBase}.");
        }

        var motivos = new List<string>();
        var indicadores = new List<Indicador>
        {
            Indicador.Informativo("empregos_formais", $"Empregos formais em {d.Municipio.NomeCompleto} ({ultimoAno})",
                volumeLocal, "vínculos", d.FonteRais),
        };

        var (tendencia, saltoEmprego) = AvaliarTendencia(d, baseTendencia, nomeBase, motivos, indicadores);
        var salario = AvaliarSalarioRelativo(d, ultimoAno, motivos, indicadores);
        var (ganhoReal, saltoSalario) = AvaliarGanhoReal(d, poucosEmpregos ? baseTendencia : d.Local, nomeBase, motivos, indicadores);
        var concentracao = AvaliarConcentracao(d, ultimoAno, volumeLocal, encolhendo: tendencia < 0, motivos, indicadores);
        var formacao = AvaliarFormacao(d, motivos, indicadores);

        int?[] pontos = d.TemCursoSuperior
            ? [tendencia, salario, ganhoReal, concentracao, formacao]
            : [tendencia, salario, ganhoReal, concentracao];
        var total = pontos.Sum(p => p ?? 0);
        var avaliados = pontos.Count(p => p is not null);

        var nivel = total >= regras.PontosVerde ? NivelVeredito.Verde
            : total >= 0 ? NivelVeredito.Amarelo
            : NivelVeredito.Vermelho;

        var confianca = poucosEmpregos || avaliados <= 1 || baseTendencia.Vinculos.Recorte(d.Anos).Pontos.Count < 3
            ? Confianca.Baixa
            : avaliados == pontos.Length ? Confianca.Alta
            : Confianca.Media;

        // Um salto num único ano torna a tendência menos previsível: confiança no máximo média.
        if ((saltoEmprego || saltoSalario) && confianca == Confianca.Alta) confianca = Confianca.Media;
        if (saltoEmprego || saltoSalario)
        {
            avisos.Add("Há um salto concentrado em um único ano. Para os pontos usamos o ritmo típico " +
                       "(a mediana das variações anuais), que não é distorcido por um ano fora da curva.");
        }

        if (d.Ipca is not null) avisos.Add("Salários comparados entre anos já descontam a inflação (IPCA).");
        avisos.Add(d.TemCursoSuperior
            ? "Formados contam cursos presenciais e a distância do estado; muitos também trabalham como autônomos, fora da RAIS."
            : "Não ligamos essa ocupação a um curso superior específico (a formação pode ser técnica, " +
              "na prática ou dividida entre várias profissões), então não medimos a concorrência de recém-formados.");

        return new Avaliacao(true, new Veredito(nivel, total, confianca, motivos), indicadores, avisos);
    }

    /// <returns>Os pontos e se a tendência tem um salto concentrado num ano.</returns>
    private (int? Pontos, bool Salto) AvaliarTendencia(
        DadosCarreira d, SerieEmprego base_, string nomeBase, List<string> motivos, List<Indicador> indicadores)
    {
        var serie = base_.Vinculos.Recorte(d.Anos);
        var cagr = serie.CalcularCagr();
        var brasil = d.Brasil?.Vinculos.Recorte(d.Anos).CalcularCagr();
        indicadores.Add(Indicador.Informativo("crescimento_anual_emprego_brasil",
            $"Crescimento do emprego por ano no Brasil ({serie.Periodo})", Percentual(brasil), "%", d.FonteRais));

        const string codigo = "crescimento_anual_emprego";
        var nome = $"Crescimento do emprego por ano em {nomeBase} ({serie.Periodo})";
        if (cagr is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "%", d.FonteRais, "Série curta demais para medir a tendência."));
            return (null, false);
        }

        var valor = Percentual(cagr)!.Value;
        var frase = (valor >= 0
            ? $"Empregos crescendo {Formatar.Percentual(cagr.Value)} ao ano em {nomeBase}"
            : $"Empregos diminuindo {Formatar.Percentual(-cagr.Value)} ao ano em {nomeBase}") + CompararComBrasil(cagr.Value, brasil) + ".";

        // Um ano fora da curva distorce o CAGR: nesse caso os pontos usam o ritmo típico.
        var (salto, tipico) = SaltoQueDistorce(serie, cagr.Value, regras.SaltoMinimoEmprego);
        var valorPontuado = tipico is null ? valor : Percentual(tipico)!.Value;
        if (salto is not null && tipico is not null)
        {
            frase += salto.Taxa > 0
                ? $" Mas quase todo esse crescimento veio de {salto.Ano} (+{Formatar.Percentual(salto.Taxa)} em um ano), " +
                  "o que pode ser algo pontual, como uma contratação em massa; "
                : $" Mas essa queda se concentra em {salto.Ano} ({Formatar.Percentual(salto.Taxa)} em um ano), " +
                  "o que pode ser algo pontual, como um fechamento; ";
            frase += $"no ritmo típico dos anos, a variação é de {Formatar.Percentual(tipico.Value)} ao ano.";
            indicadores.Add(Indicador.Informativo("crescimento_tipico_emprego",
                $"Ritmo típico do emprego por ano em {nomeBase} (mediana)", valorPontuado, "%", d.FonteRais));
        }

        var pontos = valorPontuado > regras.CrescimentoForte ? 2 : valorPontuado >= 0 ? 1 : -2;
        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, valor, "%", StatusDado.Ok, frase, d.FonteRais, pontos));
        return (pontos, salto is not null);
    }

    private int? AvaliarSalarioRelativo(DadosCarreira d, int ano, List<string> motivos, List<Indicador> indicadores)
    {
        var salario = ValorNoAno(d.Local!.SalarioMedio, ano);
        var media = ValorNoAno(d.TotalLocal?.SalarioMedio, ano);
        indicadores.Add(Indicador.Informativo("salario_medio", $"Salário médio mensal ({ano})", salario, "R$", d.FonteRais));

        const string codigo = "salario_vs_media_cidade";
        const string nome = "Salário comparado à média da cidade (média = 100)";
        var indice = Mapeamento.Razao(salario, media);
        if (indice is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "índice", d.FonteRais, "Sem a média salarial da cidade."));
            return null;
        }

        var pontos = indice >= regras.SalarioAlto ? 1 : indice < regras.SalarioBaixo ? -1 : 0;
        var diferenca = indice.Value - 100;
        var frase = Math.Abs(diferenca) < 5
            ? $"Salário na média da cidade ({Formatar.Dinheiro(salario!.Value)})."
            : $"Salário {Formatar.Decimal1(Math.Abs(diferenca))}% {(diferenca > 0 ? "acima" : "abaixo")} da média da cidade ({Formatar.Dinheiro(salario!.Value)}).";

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, indice, "índice", StatusDado.Ok, frase, d.FonteRais, pontos));
        return pontos;
    }

    /// <returns>Os pontos e se o salário real teve um salto concentrado num ano.</returns>
    private (int? Pontos, bool Salto) AvaliarGanhoReal(
        DadosCarreira d, SerieEmprego base_, string nomeBase, List<string> motivos, List<Indicador> indicadores)
    {
        const string codigo = "crescimento_real_salario";
        const string nome = "Ganho do salário acima da inflação, por ano";
        if (d.Ipca is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "%", d.FonteRais, "Inflação (IPCA) indisponível no momento."));
            return (null, false);
        }

        var real = CorrigirPelaInflacao(base_.SalarioMedio.Recorte(d.Anos), d.Ipca);
        var cagr = real.CalcularCagr();
        if (cagr is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "%", d.FonteRais, "Série curta demais para medir o ganho real."));
            return (null, false);
        }

        var valor = Percentual(cagr)!.Value;
        var frase = valor > regras.GanhoRealBom
            ? $"Salário subindo {Formatar.Percentual(cagr.Value)} ao ano acima da inflação em {nomeBase}."
            : valor < regras.PerdaRealRuim
                ? $"Salário perdendo para a inflação em {nomeBase} ({Formatar.Percentual(cagr.Value)} ao ano)."
                : $"Salário acompanhando a inflação em {nomeBase}, sem ganho real relevante.";

        var (salto, tipico) = SaltoQueDistorce(real, cagr.Value, regras.SaltoMinimoSalario);
        var valorPontuado = tipico is null ? valor : Percentual(tipico)!.Value;
        if (salto is not null && tipico is not null)
        {
            frase += salto.Taxa > 0
                ? $" Mas o ganho se concentra em {salto.Ano} (+{Formatar.Percentual(salto.Taxa)} acima da inflação em um ano), " +
                  "o que pode ter sido algo pontual, como um novo piso salarial; "
                : $" Mas a perda se concentra em {salto.Ano} ({Formatar.Percentual(salto.Taxa)} em um ano), " +
                  "o que pode ter sido algo pontual; ";
            frase += $"no ritmo típico dos anos, a variação real é de {Formatar.Percentual(tipico.Value)} ao ano.";
        }

        var pontos = valorPontuado > regras.GanhoRealBom ? 1 : valorPontuado < regras.PerdaRealRuim ? -1 : 0;
        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, valor, "%", StatusDado.Ok, frase, $"{d.FonteRais}; {d.FonteIpca}", pontos));
        return (pontos, salto is not null);
    }

    /// <summary>
    /// Quociente locacional. Ser polo de uma profissão que está perdendo empregos (<c>encolhendo</c>)
    /// não é vantagem: nesse caso a concentração não soma ponto (mais gente disputa as vagas que restam).
    /// </summary>
    private int? AvaliarConcentracao(
        DadosCarreira d, int ano, decimal volumeLocal, bool encolhendo, List<string> motivos, List<Indicador> indicadores)
    {
        const string codigo = "quociente_locacional";
        const string nome = "Concentração da profissão na cidade vs. Brasil (Brasil = 1)";
        var ql = QuocienteLocacional(
            volumeLocal,
            ValorNoAno(d.TotalLocal?.Vinculos, ano),
            ValorNoAno(d.Brasil?.Vinculos, ano),
            ValorNoAno(d.TotalBrasil?.Vinculos, ano));

        var participacao = Mapeamento.Razao(volumeLocal, ValorNoAno(d.TotalLocal?.Vinculos, ano));
        indicadores.Add(Indicador.Informativo("participacao_emprego_cidade", "Parte dos empregos formais da cidade",
            participacao, "%", d.FonteRais));

        if (ql is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "índice", d.FonteRais, "Faltam os totais da cidade ou do Brasil."));
            return null;
        }

        var valor = Math.Round(ql.Value, 2);
        var polo = valor >= regras.QuocientePolo;
        var pontos = polo ? (encolhendo ? 0 : 1) : valor < regras.QuocienteRaro ? -1 : 0;
        var frase = polo && encolhendo
            ? $"A cidade concentra {Formatar.Decimal1(valor)}× mais empregos nessa profissão que a média do Brasil, " +
              "mas eles estão diminuindo: mais gente disputando as vagas que restam."
            : polo
            ? $"A cidade concentra {Formatar.Decimal1(valor)}× mais empregos nessa profissão que a média do Brasil: é um polo."
            : valor < regras.QuocienteRaro
                ? "A profissão é rara na cidade em comparação com o Brasil: menos portas abertas."
                : "A cidade tem essa profissão em proporção parecida com a do Brasil.";

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, valor, "índice", StatusDado.Ok, frase, d.FonteRais, pontos));
        return pontos;
    }

    /// <summary>
    /// Concorrência de recém-formados: formados por ano para cada 100 empregos formais do estado.
    /// Também diz onde dá para estudar de graça (sem pontos: ajuda quem vai estudar, não muda o mercado).
    /// </summary>
    private int? AvaliarFormacao(DadosCarreira d, List<string> motivos, List<Indicador> indicadores)
    {
        if (d.Formacao is null) return null;

        const string codigo = "formados_por_100_empregos";
        var nome = $"Formados por ano para cada 100 empregos formais em {d.Municipio.Uf}";
        var fonte = d.Formacao.Fonte;
        if (!d.Formacao.TemDados)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "formados", fonte, d.Formacao.Motivo ?? "Sem dados de formação."));
            return null;
        }

        var f = d.Formacao.Dados!;
        var cursos = ResumirCursos(f.Cursos);
        var empregosEstado = ValorNoAnoOuUltimo(d.Estado?.Vinculos, f.Ano);
        var empregosBrasil = ValorNoAnoOuUltimo(d.Brasil?.Vinculos, f.Ano);
        var pressaoBrasil = PorCem(f.ConcluintesBrasil, empregosBrasil);
        indicadores.Add(Indicador.Informativo("formados_ano_estado", $"Formados em {cursos} em {d.Municipio.Uf} ({f.Ano})",
            f.ConcluintesEstado, "pessoas", fonte));
        indicadores.Add(Indicador.Informativo("formados_por_100_empregos_brasil",
            $"Formados por ano para cada 100 empregos formais no Brasil ({f.Ano})", pressaoBrasil, "formados", fonte));

        var pressao = PorCem(f.ConcluintesEstado, empregosEstado);
        int? pontos = null;
        if (pressao is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "formados", fonte, "Sem o número de empregos da área no estado."));
        }
        else
        {
            var valor = pressao.Value;
            var relativo = pressaoBrasil is > 0 ? valor / pressaoBrasil.Value : (decimal?)null;
            pontos = relativo is null ? 0
                : relativo >= regras.FormadosAcimaDoBrasil ? -1
                : relativo <= regras.FormadosAbaixoDoBrasil ? 1
                : 0;
            var frase = $"Em {d.Municipio.Uf} se formam {Formatar.Numero(f.ConcluintesEstado)} pessoas por ano em {cursos}: " +
                        $"{Formatar.Decimal1(valor)} para cada 100 empregos formais da área";
            frase += pressaoBrasil is null ? "." : pontos switch
            {
                1 => $", menos que no Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): pouca concorrência de recém-formados.",
                -1 => $", mais que no Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): muita concorrência de recém-formados pelas vagas.",
                _ => $", parecido com o Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): concorrência na média do país.",
            };
            if (pressaoBrasil >= regras.FormadosMuitosNoBrasil)
                frase += " Mesmo no país, se forma muita gente para cada vaga com carteira: boa parte trabalha como autônoma.";
            motivos.Add(frase);
            indicadores.Add(new Indicador(codigo, nome, valor, "formados", StatusDado.Ok, frase, $"{fonte}; {d.FonteRais}", pontos));
        }

        // Onde estudar de graça.
        var publicas = f.PublicasNaCidade;
        indicadores.Add(Indicador.Informativo("cursos_publicos_cidade", $"Cursos públicos e gratuitos em {d.Municipio.Nome}",
            publicas.Count, "cursos", fonte));
        if (publicas.Count > 0)
        {
            var lista = string.Join("; ", publicas.Select(p => $"{p.Curso}, {p.Instituicao}{(p.Presencial ? "" : ", a distância")}"));
            motivos.Add($"Dá para estudar de graça em {d.Municipio.Nome}: {lista}.");
        }
        else
        {
            motivos.Add(f.CidadesComPublicaNoEstado > 0
                ? $"Não há curso público na área em {d.Municipio.Nome}; em {d.Municipio.Uf}, {f.CidadesComPublicaNoEstado} cidades têm."
                : $"Não há curso público presencial na área em {d.Municipio.Uf}.");
        }

        return pontos;
    }

    /// <summary>
    /// Um salto só distorce o resultado quando empurra a média do período para longe do ritmo
    /// típico: salto para cima com mediana abaixo da média, ou para baixo com mediana acima.
    /// Uma série que sobe vários anos e depois cai (ex.: salário em Picos) não é salto.
    /// </summary>
    private (Salto? Salto, decimal? Tipico) SaltoQueDistorce(SerieTemporal serie, decimal cagr, decimal variacaoMinima)
    {
        var salto = serie.DetectarSalto(variacaoMinima, regras.ParticipacaoMinimaSalto);
        var tipico = salto is null ? null : serie.MedianaVariacaoAnual();
        if (salto is null || tipico is null) return (null, null);

        var distorce = salto.Taxa > 0 ? tipico < cagr : tipico > cagr;
        return distorce ? (salto, tipico) : (null, null);
    }

    /// <summary>Os cursos com mais formados primeiro; acima de 3, resume ("e mais 38 cursos").</summary>
    private static string ResumirCursos(IReadOnlyList<string> cursos) =>
        cursos.Count <= 3
            ? string.Join(", ", cursos)
            : $"{string.Join(", ", cursos.Take(3))} e mais {cursos.Count - 3} cursos";

    private static decimal? ValorNoAnoOuUltimo(SerieTemporal? serie, int ano) =>
        ValorNoAno(serie, ano) ?? serie?.Ultimo?.Valor;

    private static decimal? PorCem(decimal formados, decimal? empregos) =>
        empregos is > 0 ? Math.Round(formados / empregos.Value * 100, 1) : null;

    private static decimal? Percentual(decimal? taxa) => Mapeamento.Percentual(taxa);

    /// <summary>
    /// Comparação escrita por extenso ("mais que", "enquanto no Brasil diminuem"…).
    /// Versões curtas como "(abaixo do Brasil: 7,7%)" foram lidas ao contrário pela IA local.
    /// </summary>
    private static string CompararComBrasil(decimal local, decimal? brasil)
    {
        if (brasil is null) return "";
        var b = brasil.Value;
        var taxaBrasil = Formatar.Percentual(Math.Abs(b));

        return (local >= 0, b >= 0) switch
        {
            (true, true) => $", {(local >= b ? "mais" : "menos")} que a média do Brasil ({taxaBrasil} ao ano)",
            (true, false) => $", enquanto no Brasil diminuem {taxaBrasil} ao ano",
            (false, true) => $", enquanto no Brasil crescem {taxaBrasil} ao ano",
            (false, false) => $", {(local <= b ? "mais rápido" : "mais devagar")} que no Brasil ({taxaBrasil} ao ano)",
        };
    }
}
