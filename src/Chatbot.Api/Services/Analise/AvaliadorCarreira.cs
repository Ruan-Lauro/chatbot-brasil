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
    Localidade Area,
    int Anos,
    SerieEmprego? Local,
    SerieEmprego? Superior,
    SerieEmprego? Brasil,
    SerieEmprego? TotalLocal,
    SerieEmprego? TotalBrasil,
    SerieTemporal? Ipca,
    string FonteRais,
    string? FonteIpca,
    ResultadoFonte<DadosFormacao>? Formacao = null)
{
    /// <summary>Admissões e desligamentos dos últimos 12 meses no lugar e na área de cima (Novo CAGED).</summary>
    public ResultadoFonte<MomentoEmprego>? MomentoLocal { get; init; }
    public ResultadoFonte<MomentoEmprego>? MomentoAcima { get; init; }

    /// <summary>A ocupação tem curso superior correspondente (senão, a formação não entra na nota).</summary>
    public bool TemCursoSuperior => Formacao is not null;

    public bool EhBrasil => Area.Nivel == NivelLocalidade.Brasil;

    /// <summary>
    /// A área "de cima" (série <see cref="Superior"/>), usada quando a área tem poucos empregos:
    /// o estado da cidade; o Brasil para estado e região; nenhuma para o Brasil.
    /// </summary>
    public Localidade? AreaAcima => Geografia.AreaAcima(Area);

    /// <summary>Onde se contam os formados: o estado para uma cidade; a própria área nos outros casos.</summary>
    public Localidade AreaFormacao => Area.Nivel == NivelLocalidade.Municipio ? AreaAcima ?? Area : Area;
}

/// <summary>Limites usados nas regras. Ficam num lugar só para ajustar e testar com facilidade.</summary>
public sealed class RegrasCarreira
{
    /// <summary>Abaixo disto, os números do lugar oscilam demais: usamos a tendência da área de cima (estado ou Brasil).</summary>
    public int VolumeMinimoLocal { get; init; } = 50;

    /// <summary>Crescimento do emprego (% ao ano) acima do qual a tendência vale +2.</summary>
    public decimal CrescimentoForte { get; init; } = 3.0m;

    /// <summary>Salário em relação à média do lugar (média = 100).</summary>
    public decimal SalarioAlto { get; init; } = 120m;
    public decimal SalarioBaixo { get; init; } = 80m;

    /// <summary>Ganho real do salário (% ao ano, acima da inflação).</summary>
    public decimal GanhoRealBom { get; init; } = 1.0m;
    public decimal PerdaRealRuim { get; init; } = -1.0m;

    /// <summary>Quociente locacional: polo da profissão ou profissão rara no lugar (não se aplica ao Brasil).</summary>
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

    /// <summary>
    /// Diferença (em pontos percentuais no período) entre a variação dos formados e a dos empregos
    /// a partir da qual a concorrência "tende a aumentar" ou "tende a diminuir". Só informa, não pontua.
    /// </summary>
    public decimal DiferencaRitmoFormados { get; init; } = 10m;
}

/// <summary>
/// "Vale a pena trabalhar nessa profissão nesse lugar (cidade, estado, região ou Brasil)?" Regras determinísticas e explicáveis:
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
                $"A RAIS não registra empregos formais de {d.Ocupacao.Nome.ToLowerInvariant()} {d.Area.Em}.");
        }

        var localVinculos = d.Local.Vinculos.Recorte(d.Anos);
        var ultimoAno = localVinculos.Ultimo!.Ano;
        var volumeLocal = localVinculos.Ultimo.Valor;
        var poucosEmpregos = volumeLocal < regras.VolumeMinimoLocal;

        // Base da tendência: o próprio lugar, ou a área de cima quando o lugar tem poucos empregos.
        var usaAreaAcima = poucosEmpregos && d.Superior is not null && d.AreaAcima is not null;
        var (baseTendencia, lugarBase) = usaAreaAcima ? (d.Superior!, d.AreaAcima!) : (d.Local, d.Area);
        if (usaAreaAcima)
        {
            avisos.Add($"{Maiuscula(d.Area.Nome)} tem poucos empregos formais nessa ocupação ({Formatar.Numero(volumeLocal)}). " +
                       $"Por isso a tendência considerada é a {lugarBase.De}.");
        }

        var motivos = new List<string>();
        var indicadores = new List<Indicador>
        {
            Indicador.Informativo("empregos_formais", $"Empregos formais {d.Area.Em} ({ultimoAno})",
                volumeLocal, "vínculos", d.FonteRais),
        };

        var (tendencia, saltoEmprego) = AvaliarTendencia(d, baseTendencia, lugarBase, motivos, indicadores);
        MomentoAtual.Adicionar(usaAreaAcima ? d.MomentoAcima : d.MomentoLocal, lugarBase, baseTendencia, tendencia,
            motivos, indicadores, avisos);
        var salario = AvaliarSalarioRelativo(d, ultimoAno, motivos, indicadores);
        var (ganhoReal, saltoSalario) = AvaliarGanhoReal(d, baseTendencia, lugarBase, motivos, indicadores);
        var concentracao = AvaliarConcentracao(d, ultimoAno, volumeLocal, encolhendo: tendencia < 0, motivos, indicadores);
        var formacao = AvaliarFormacao(d, motivos, indicadores);

        // Só contam os indicadores que se aplicam: no Brasil não há concentração nem comparação de formados.
        var pontos = new List<int?> { tendencia, salario, ganhoReal };
        if (!d.EhBrasil) pontos.Add(concentracao);
        if (d.TemCursoSuperior && !d.EhBrasil) pontos.Add(formacao);
        var total = pontos.Sum(p => p ?? 0);
        var avaliados = pontos.Count(p => p is not null);

        var nivel = total >= regras.PontosVerde ? NivelVeredito.Verde
            : total >= 0 ? NivelVeredito.Amarelo
            : NivelVeredito.Vermelho;

        var confianca = poucosEmpregos || avaliados <= 1 || baseTendencia.Vinculos.Recorte(d.Anos).Pontos.Count < 3
            ? Confianca.Baixa
            : avaliados == pontos.Count ? Confianca.Alta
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
        DadosCarreira d, SerieEmprego base_, Localidade lugar, List<string> motivos, List<Indicador> indicadores)
    {
        var serie = base_.Vinculos.Recorte(d.Anos);
        // Comparar o Brasil com ele mesmo não diz nada.
        var brasil = lugar.Nivel == NivelLocalidade.Brasil ? null : d.Brasil?.Vinculos.Recorte(d.Anos).CalcularCagr();
        if (lugar.Nivel != NivelLocalidade.Brasil)
        {
            indicadores.Add(Indicador.Informativo("crescimento_anual_emprego_brasil",
                $"Crescimento do emprego por ano no Brasil ({serie.Periodo})", Percentual(brasil), "%", d.FonteRais));
        }

        const string codigo = "crescimento_anual_emprego";
        var nome = $"Crescimento do emprego por ano {lugar.Em} ({serie.Periodo})";
        var t = TendenciaEmprego.Avaliar(serie, brasil, lugar,
            regras.CrescimentoForte, regras.SaltoMinimoEmprego, regras.ParticipacaoMinimaSalto);
        if (t is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "%", d.FonteRais, "Série curta demais para medir a tendência."));
            return (null, false);
        }

        if (t.Tipico is not null)
        {
            indicadores.Add(Indicador.Informativo("crescimento_tipico_emprego",
                $"Ritmo típico do emprego por ano {lugar.Em} (mediana)", t.Tipico, "%", d.FonteRais));
        }

        motivos.Add(t.Frase);
        indicadores.Add(new Indicador(codigo, nome, t.Valor, "%", StatusDado.Ok, t.Frase, d.FonteRais, t.Pontos)
        {
            Calculo = Calculos.TaxaComposta(serie, "empregos"),
        });
        return (t.Pontos, t.Salto is not null);
    }

    private int? AvaliarSalarioRelativo(DadosCarreira d, int ano, List<string> motivos, List<Indicador> indicadores)
    {
        var salario = ValorNoAno(d.Local!.SalarioMedio, ano);
        var media = ValorNoAno(d.TotalLocal?.SalarioMedio, ano);
        indicadores.Add(Indicador.Informativo("salario_medio", $"Salário médio mensal ({ano})", salario, "R$", d.FonteRais));

        const string codigo = "salario_vs_media_cidade";
        var nome = $"Salário comparado à média {d.Area.DoTipo} (média = 100)";
        var indice = Mapeamento.Razao(salario, media);
        if (indice is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "índice", d.FonteRais, $"Sem a média salarial {d.Area.DoTipo}."));
            return null;
        }

        var pontos = indice >= regras.SalarioAlto ? 1 : indice < regras.SalarioBaixo ? -1 : 0;
        var diferenca = indice.Value - 100;
        var frase = Math.Abs(diferenca) < 5
            ? $"Salário na média {d.Area.DoTipo} ({Formatar.Dinheiro(salario!.Value)})."
            : $"Salário {Formatar.Decimal1(Math.Abs(diferenca))}% {(diferenca > 0 ? "acima" : "abaixo")} da média {d.Area.DoTipo} ({Formatar.Dinheiro(salario!.Value)}).";

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, indice, "índice", StatusDado.Ok, frase, d.FonteRais, pontos)
        {
            Calculo = $"{Formatar.Dinheiro(salario!.Value)} (salário médio da profissão em {ano}) ÷ " +
                      $"{Formatar.Dinheiro(media!.Value)} (salário médio de todos os empregos formais {d.Area.DoTipo}) × 100",
        });
        return pontos;
    }

    /// <returns>Os pontos e se o salário real teve um salto concentrado num ano.</returns>
    private (int? Pontos, bool Salto) AvaliarGanhoReal(
        DadosCarreira d, SerieEmprego base_, Localidade lugar, List<string> motivos, List<Indicador> indicadores)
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
            ? $"Salário subindo {Formatar.Percentual(cagr.Value)} ao ano acima da inflação {lugar.Em}."
            : valor < regras.PerdaRealRuim
                ? $"Salário perdendo para a inflação {lugar.Em} ({Formatar.Percentual(cagr.Value)} ao ano)."
                : $"Salário acompanhando a inflação {lugar.Em}, sem ganho real relevante.";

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
        indicadores.Add(new Indicador(codigo, nome, valor, "%", StatusDado.Ok, frase, $"{d.FonteRais}; {d.FonteIpca}", pontos)
        {
            Calculo = Calculos.TaxaComposta(real, "salário médio corrigido pelo IPCA") ,
        });
        return (pontos, salto is not null);
    }

    /// <summary>
    /// Quociente locacional. Ser polo de uma profissão que está perdendo empregos (<c>encolhendo</c>)
    /// não é vantagem: nesse caso a concentração não soma ponto (mais gente disputa as vagas que restam).
    /// </summary>
    private int? AvaliarConcentracao(
        DadosCarreira d, int ano, decimal volumeLocal, bool encolhendo, List<string> motivos, List<Indicador> indicadores)
    {
        if (d.EhBrasil) return null; // o Brasil comparado com ele mesmo é sempre 1

        const string codigo = "quociente_locacional";
        var nome = $"Concentração da profissão {d.Area.Em} vs. Brasil (Brasil = 1)";
        var sujeito = Maiuscula(d.Area.Tipo);
        var ql = QuocienteLocacional(
            volumeLocal,
            ValorNoAno(d.TotalLocal?.Vinculos, ano),
            ValorNoAno(d.Brasil?.Vinculos, ano),
            ValorNoAno(d.TotalBrasil?.Vinculos, ano));

        var participacao = Mapeamento.Razao(volumeLocal, ValorNoAno(d.TotalLocal?.Vinculos, ano));
        indicadores.Add(Indicador.Informativo("participacao_emprego_cidade", $"Parte dos empregos formais {d.Area.DoTipo}",
            participacao, "%", d.FonteRais));

        if (ql is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "índice", d.FonteRais, $"Faltam os totais {d.Area.DoTipo} ou do Brasil."));
            return null;
        }

        var valor = Math.Round(ql.Value, 2);
        var polo = valor >= regras.QuocientePolo;
        var pontos = polo ? (encolhendo ? 0 : 1) : valor < regras.QuocienteRaro ? -1 : 0;
        var frase = polo && encolhendo
            ? $"{sujeito} concentra {Formatar.Decimal1(valor)}× mais empregos nessa profissão que a média do Brasil, " +
              "mas eles estão diminuindo: mais gente disputando as vagas que restam."
            : polo
            ? $"{sujeito} concentra {Formatar.Decimal1(valor)}× mais empregos nessa profissão que a média do Brasil: é um polo."
            : valor < regras.QuocienteRaro
                ? $"A profissão é rara {d.Area.Em} em comparação com o Brasil: menos portas abertas."
                : $"{sujeito} tem essa profissão em proporção parecida com a do Brasil.";

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, valor, "índice", StatusDado.Ok, frase, d.FonteRais, pontos)
        {
            Calculo = Calculos.Quociente(volumeLocal, ValorNoAno(d.TotalLocal?.Vinculos, ano)!.Value,
                ValorNoAno(d.Brasil?.Vinculos, ano)!.Value, ValorNoAno(d.TotalBrasil?.Vinculos, ano)!.Value, d.Area.DoTipo, ano),
        });
        return pontos;
    }

    /// <summary>
    /// Concorrência de recém-formados: formados por ano para cada 100 empregos formais do estado.
    /// Também diz onde dá para estudar de graça (sem pontos: ajuda quem vai estudar, não muda o mercado).
    /// </summary>
    private int? AvaliarFormacao(DadosCarreira d, List<string> motivos, List<Indicador> indicadores)
    {
        if (d.Formacao is null) return null;

        var area = d.AreaFormacao;
        const string codigo = "formados_por_100_empregos";
        var nome = $"Formados por ano para cada 100 empregos formais {area.Em}" + (d.Formacao.Dados is { } ff ? $" ({ff.Ano})" : "");
        var fonte = d.Formacao.Fonte;
        if (!d.Formacao.TemDados)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "formados", fonte, d.Formacao.Motivo ?? "Sem dados de formação."));
            return null;
        }

        var f = d.Formacao.Dados!;
        var cursos = ResumirCursos(f.Cursos);
        // Empregos da mesma área dos formados: o estado (série de cima) para uma cidade; a própria área nos outros casos.
        var serieArea = d.Area.Nivel == NivelLocalidade.Municipio ? d.Superior : d.Local;
        var empregosArea = ValorNoAnoOuUltimo(serieArea?.Vinculos, f.Ano);
        var empregosBrasil = ValorNoAnoOuUltimo(d.Brasil?.Vinculos, f.Ano);
        // Os empregos são do mesmo ano dos formados (o último Censo); se a RAIS não tiver esse ano, o mais recente.
        var anoEmpregosArea = AnoUsado(serieArea?.Vinculos, f.Ano);
        var pressaoBrasil = PorCem(f.ConcluintesBrasil, empregosBrasil);
        indicadores.Add(Indicador.Informativo("formados_ano_estado", $"Formados em {cursos} {area.Em} ({f.Ano})",
            f.ConcluintesArea, "pessoas", fonte));
        if (!d.EhBrasil)
        {
            indicadores.Add(Indicador.Informativo("formados_por_100_empregos_brasil",
                $"Formados por ano para cada 100 empregos formais no Brasil ({f.Ano})", pressaoBrasil, "formados", fonte) with
            {
                Calculo = empregosBrasil is null ? null
                    : $"{Formatar.Numero(f.ConcluintesBrasil)} formados em {f.Ano} ÷ {Formatar.Numero(empregosBrasil.Value)} " +
                      $"empregos formais em {AnoUsado(d.Brasil?.Vinculos, f.Ano)} × 100",
            });
        }

        var pressao = PorCem(f.ConcluintesArea, empregosArea);
        int? pontos = null;
        if (pressao is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "formados", fonte, $"Sem o número de empregos da área {area.Em}."));
        }
        else
        {
            var valor = pressao.Value;
            var frase = $"{Maiuscula(area.Em)} se formam {Formatar.Numero(f.ConcluintesArea)} pessoas por ano em {cursos}: " +
                        $"{Formatar.Decimal1(valor)} para cada 100 empregos formais da área";
            if (d.EhBrasil)
            {
                // Sem com quem comparar: o número é mostrado, mas não pontua (e a frase diz isso,
                // porque a IA local chamava qualquer número de "muita concorrência").
                frase += ". Sem outro lugar para comparar, esse número não indica muita nem pouca concorrência.";
            }
            else
            {
                var relativo = pressaoBrasil is > 0 ? valor / pressaoBrasil.Value : (decimal?)null;
                pontos = relativo is null ? 0
                    : relativo >= regras.FormadosAcimaDoBrasil ? -1
                    : relativo <= regras.FormadosAbaixoDoBrasil ? 1
                    : 0;
                frase += pressaoBrasil is null ? "." : pontos switch
                {
                    1 => $", menos que no Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): pouca concorrência de recém-formados.",
                    -1 => $", mais que no Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): muita concorrência de recém-formados pelas vagas.",
                    _ => $", parecido com o Brasil ({Formatar.Decimal1(pressaoBrasil.Value)}): concorrência na média do país.",
                };
            }
            var formadosPor100NoBrasil = d.EhBrasil ? valor : pressaoBrasil;
            if (formadosPor100NoBrasil >= regras.FormadosMuitosNoBrasil)
                frase += " Mesmo no país, se forma muita gente para cada vaga com carteira: boa parte trabalha como autônoma.";
            // No Brasil o número não pontua: fica nos indicadores, mas não vira motivo (a IA local
            // opinava sobre ele, ora "muita", ora "pouca" concorrência).
            if (!d.EhBrasil) motivos.Add(frase);
            indicadores.Add(new Indicador(codigo, nome, valor, "formados", StatusDado.Ok, frase, $"{fonte}; {d.FonteRais}", pontos)
            {
                Calculo = $"{Formatar.Numero(f.ConcluintesArea)} formados em {f.Ano} ÷ {Formatar.Numero(empregosArea!.Value)} " +
                          $"empregos formais em {anoEmpregosArea} × 100",
            });
        }

        EvolucaoDosFormados(d, f, serieArea, cursos, fonte, motivos, indicadores);

        indicadores.Add(d.Area.Nivel == NivelLocalidade.Municipio
            ? Indicador.Informativo("cursos_publicos_cidade", $"Cursos públicos e gratuitos em {NomeDaCidade(d.Area)}",
                f.PublicasNaCidade.Count, "cursos", fonte)
            : Indicador.Informativo("cidades_com_curso_publico", $"Cidades com curso público e gratuito na área {area.Em}",
                f.CidadesComPublica, "cidades", fonte));
        motivos.Add(OndeEstudarDeGraca(d, f));
        return pontos;
    }

    /// <summary>
    /// Formados de anos atrás para hoje, comparados com os empregos da mesma área nos mesmos anos.
    /// Só informa (sem pontos): o número de formados por vaga já entra no veredito.
    /// </summary>
    private void EvolucaoDosFormados(DadosCarreira d, DadosFormacao f, SerieEmprego? serieArea, string cursos,
        string fonte, List<string> motivos, List<Indicador> indicadores)
    {
        if (f.HistoricoArea is not { Pontos.Count: >= 2 } historico) return;

        var area = d.AreaFormacao;
        var (inicio, fim) = (historico.Primeiro!, historico.Ultimo!);
        if (inicio.Valor <= 0) return;
        var variacao = fim.Valor / inicio.Valor - 1;
        var frase = $"{Maiuscula(area.Em)}, os formados em {cursos} passaram de {Formatar.Numero(inicio.Valor)} ({inicio.Ano}) " +
                    $"para {Formatar.Numero(fim.Valor)} ({fim.Ano}), {Sinal(variacao)}";

        var empregosInicio = ValorNoAno(serieArea?.Vinculos, inicio.Ano);
        var empregosFim = ValorNoAno(serieArea?.Vinculos, fim.Ano);
        string fonteIndicador = fonte;
        if (empregosInicio is > 0 && empregosFim is not null)
        {
            var variacaoEmpregos = empregosFim.Value / empregosInicio.Value - 1;
            var diferenca = (variacao - variacaoEmpregos) * 100;
            var empregosNoPeriodo = new SerieTemporal("Empregos", "vínculos",
                serieArea!.Vinculos.Pontos.Where(p => p.Ano >= inicio.Ano && p.Ano <= fim.Ano));
            var salto = empregosNoPeriodo.DetectarSalto(regras.SaltoMinimoEmprego, regras.ParticipacaoMinimaSalto);
            frase += $"; os empregos formais da profissão {area.Em} variaram {Sinal(variacaoEmpregos)} no mesmo período" +
                     (salto is not null
                         ? $", mas com um salto em {salto.Ano} ({Sinal(salto.Taxa)} em um ano), então não dá para comparar os dois ritmos."
                      : diferenca >= regras.DiferencaRitmoFormados ? ": a concorrência de recém-formados tende a aumentar."
                      : diferenca <= -regras.DiferencaRitmoFormados ? ": a concorrência de recém-formados tende a diminuir."
                      : ": formados e empregos crescem no mesmo ritmo.");
            fonteIndicador = $"{fonte}; {d.FonteRais}";
            motivos.Add(frase);
        }
        else
        {
            frase += ".";
        }

        indicadores.Add(new Indicador("variacao_formados", $"Variação dos formados {area.Em} ({inicio.Ano}–{fim.Ano})",
            Percentual(variacao), "%", StatusDado.Ok, frase, fonteIndicador, Pontos: null));
    }

    /// <summary>0,5 → "+50,0%"; −0,1 → "-10,0%".</summary>
    private static string Sinal(decimal taxa) => (taxa > 0 ? "+" : "") + Formatar.Percentual(taxa);

    /// <summary>Onde estudar de graça (sem pontos: ajuda quem vai estudar, não muda o mercado).</summary>
    private static string OndeEstudarDeGraca(DadosCarreira d, DadosFormacao f)
    {
        var area = d.AreaFormacao;
        if (d.Area.Nivel == NivelLocalidade.Municipio)
        {
            var cidade = NomeDaCidade(d.Area);
            var publicas = f.PublicasNaCidade;
            if (publicas.Count > 0)
            {
                var lista = string.Join("; ", publicas.Select(p => $"{p.Curso}, {p.Instituicao}{(p.Presencial ? "" : ", a distância")}"));
                return $"Dá para estudar de graça em {cidade}: {lista}.";
            }
            return f.CidadesComPublica > 0
                ? $"Não há curso público na área em {cidade}; {area.Em}, {f.CidadesComPublica} cidades têm."
                : $"Não há curso público presencial na área {area.Em}.";
        }

        if (f.CidadesComPublica == 0) return $"Não há curso público presencial na área {area.Em}.";
        var exemplos = f.PrincipaisCidades.Count == 0 ? "" : $", como {JuntarComE(f.PrincipaisCidades.Take(3).ToList())}";
        return $"Dá para estudar de graça em {Formatar.Numero(f.CidadesComPublica)} cidades {area.De}{exemplos}.";
    }

    /// <summary>"Picos (PI)" → "Picos".</summary>
    private static string NomeDaCidade(Localidade cidade)
    {
        var parenteses = cidade.Nome.LastIndexOf(" (", StringComparison.Ordinal);
        return parenteses > 0 ? cidade.Nome[..parenteses] : cidade.Nome;
    }

    private static string JuntarComE(IReadOnlyList<string> itens) =>
        itens.Count <= 1 ? string.Join("", itens) : $"{string.Join(", ", itens.Take(itens.Count - 1))} e {itens[^1]}";

    private static string Maiuscula(string texto) => texto.Length == 0 ? texto : char.ToUpper(texto[0]) + texto[1..];

    private (Salto? Salto, decimal? Tipico) SaltoQueDistorce(SerieTemporal serie, decimal cagr, decimal variacaoMinima) =>
        TendenciaEmprego.SaltoQueDistorce(serie, cagr, variacaoMinima, regras.ParticipacaoMinimaSalto);

    /// <summary>Os cursos com mais formados primeiro; acima de 3, resume ("e mais 38 cursos").</summary>
    private static string ResumirCursos(IReadOnlyList<string> cursos) =>
        cursos.Count <= 3
            ? string.Join(", ", cursos)
            : $"{string.Join(", ", cursos.Take(3))} e mais {cursos.Count - 3} cursos";

    private static decimal? ValorNoAnoOuUltimo(SerieTemporal? serie, int ano) =>
        ValorNoAno(serie, ano) ?? serie?.Ultimo?.Valor;

    private static int? AnoUsado(SerieTemporal? serie, int ano) =>
        ValorNoAno(serie, ano) is not null ? ano : serie?.Ultimo?.Ano;

    private static decimal? PorCem(decimal formados, decimal? empregos) =>
        empregos is > 0 ? Math.Round(formados / empregos.Value * 100, 1) : null;

    private static decimal? Percentual(decimal? taxa) => Mapeamento.Percentual(taxa);
}
