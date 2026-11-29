using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using static Chatbot.Api.Services.Analise.CalculadoraIndicadores;

namespace Chatbot.Api.Services.Analise;

/// <summary>Tudo que o avaliador de setor precisa, já buscado nas fontes.</summary>
public sealed record DadosSetor(
    Setor Setor,
    Localidade Area,
    int Anos,
    SerieEmprego? Local,
    SerieEmprego? Superior,
    SerieEmprego? Brasil,
    SerieEmprego? TotalLocal,
    SerieEmprego? TotalBrasil,
    SerieTemporal? PopulacaoLocal,
    SerieTemporal? PopulacaoBrasil,
    SerieTemporal? PibLocal,
    SerieTemporal? PibBrasil,
    string FonteRais,
    string? FontePopulacao,
    string? FontePib)
{
    public bool EhBrasil => Area.Nivel == NivelLocalidade.Brasil;

    /// <summary>Admissões e desligamentos dos últimos 12 meses no setor (Novo CAGED), no lugar e na área de cima.</summary>
    public ResultadoFonte<MomentoEmprego>? MomentoLocal { get; init; }
    public ResultadoFonte<MomentoEmprego>? MomentoAcima { get; init; }

    /// <summary>Estabelecimentos da atividade no lugar e no Brasil (IBGE, CEMPRE).</summary>
    public DadosEstabelecimentos? EstabelecimentosLocal { get; init; }
    public DadosEstabelecimentos? EstabelecimentosBrasil { get; init; }
    public string? FonteEstabelecimentos { get; init; }

    /// <summary>A área "de cima": o estado da cidade; o Brasil para estado e região.</summary>
    public Localidade? AreaAcima => Geografia.AreaAcima(Area);
}

/// <summary>Limites das regras do setor. Ficam num lugar só para ajustar e testar com facilidade.</summary>
public sealed class RegrasSetor
{
    /// <summary>Abaixo disto, a tendência do lugar oscila demais: usamos a da área de cima.</summary>
    public int VolumeMinimoLocal { get; init; } = 50;

    /// <summary>Crescimento do emprego no setor (% ao ano) acima do qual a tendência vale +2.</summary>
    public decimal CrescimentoForte { get; init; } = 3.0m;

    /// <summary>
    /// Habitantes por emprego do setor, em relação ao Brasil (Brasil = 1). Muitos habitantes para
    /// poucos empregos sugere espaço (+1); poucos sugere muita oferta para a população (−1).
    /// </summary>
    public decimal HabitantesComEspaco { get; init; } = 1.5m;
    public decimal HabitantesSaturado { get; init; } = 0.67m;

    /// <summary>PIB por habitante em relação ao Brasil: mais renda circulando para consumo (+1) ou menos (−1).</summary>
    public decimal RendaAlta { get; init; } = 1.25m;
    public decimal RendaBaixa { get; init; } = 0.75m;

    /// <summary>Quociente locacional, para setores que vendem para fora (indústria, agro…).</summary>
    public decimal QuocientePolo { get; init; } = 1.2m;
    public decimal QuocienteRaro { get; init; } = 0.5m;

    /// <summary>Pontos mínimos para verde (o máximo é 4: tendência +2 e dois indicadores de +1).</summary>
    public int PontosVerde { get; init; } = 2;

    public decimal SaltoMinimoEmprego { get; init; } = 0.40m;
    public decimal ParticipacaoMinimaSalto { get; init; } = 0.5m;
}

/// <summary>
/// "Vale a pena abrir um negócio desse setor nesse lugar?" Mesmo contrato do avaliador de carreira:
/// regras determinísticas, cada indicador soma ou tira pontos e vira uma frase.
/// A análise é do mercado do setor, nunca de uma empresa: não é recomendação de investimento.
/// </summary>
public sealed class AvaliadorSetor(RegrasSetor regras) : IAvaliador<DadosSetor>
{
    public const string AvisoInvestimento =
        "Análise educativa do mercado do setor com dados públicos; não é recomendação de investimento " +
        "nem avaliação de uma empresa específica.";

    public Avaliacao Avaliar(DadosSetor d)
    {
        var avisos = new List<string> { Mapeamento.AvisoRais, AvisoInvestimento };
        var nomeSetor = d.Setor.Nome.ToLowerInvariant();

        if (d.Local is null || d.Local.Vinculos.Vazia)
        {
            return new Avaliacao(false, null, [], avisos,
                $"A RAIS não registra empregos formais no setor \"{nomeSetor}\" {d.Area.Em}.");
        }

        var vinculos = d.Local.Vinculos.Recorte(d.Anos);
        var ultimoAno = vinculos.Ultimo!.Ano;
        var volume = vinculos.Ultimo.Valor;
        var poucos = volume < regras.VolumeMinimoLocal;

        var usaAreaAcima = poucos && d.Superior is not null && d.AreaAcima is not null;
        var (baseTendencia, lugarBase) = usaAreaAcima ? (d.Superior!, d.AreaAcima!) : (d.Local, d.Area);
        if (usaAreaAcima)
        {
            avisos.Add($"{Maiuscula(d.Area.Nome)} tem poucos empregos formais nesse setor ({Formatar.Numero(volume)}). " +
                       $"Por isso a tendência considerada é a {lugarBase.De}.");
        }

        var motivos = new List<string>();
        var indicadores = new List<Indicador>
        {
            Indicador.Informativo("empregos_formais", $"Empregos formais no setor {d.Area.Em} ({ultimoAno})",
                volume, "vínculos", d.FonteRais),
            Indicador.Informativo("salario_medio", $"Salário médio mensal no setor ({ultimoAno})",
                ValorNoAno(d.Local.SalarioMedio, ultimoAno), "R$", d.FonteRais),
        };

        var (tendencia, salto) = AvaliarTendencia(d, baseTendencia, lugarBase, motivos, indicadores);
        MomentoAtual.Adicionar(usaAreaAcima ? d.MomentoAcima : d.MomentoLocal, lugarBase, baseTendencia, tendencia,
            motivos, indicadores, avisos);
        var pontos = new List<int?> { tendencia };

        if (!d.EhBrasil)
        {
            // Quantos estabelecimentos do ramo existem: para quem vende ao morador, a concorrência passa
            // a ser medida por estabelecimento (e não por emprego), que é o que o empreendedor enfrenta.
            var porEstabelecimento = AvaliarEstabelecimentos(d, motivos, indicadores, avisos);
            if (d.Setor.AtendeMoradores)
            {
                var porEmprego = AvaliarHabitantes(d, ultimoAno, volume, motivos, indicadores, pontua: porEstabelecimento is null);
                pontos.Add(porEstabelecimento ?? porEmprego);
                pontos.Add(AvaliarRenda(d, motivos, indicadores));
                avisos.Add("Habitantes por emprego compara o tamanho do setor com a população; negócios sem " +
                           "empregados (como o MEI) não entram na conta.");
            }
            else
            {
                pontos.Add(AvaliarConcentracao(d, ultimoAno, volume, encolhendo: tendencia < 0, motivos, indicadores));
                avisos.Add("Esse setor vende para fora do lugar (outras cidades, outros estados ou outros países), " +
                           "então não comparamos com a população nem com a renda local, e sim com a concentração do setor.");
            }
        }

        var total = pontos.Sum(p => p ?? 0);
        var avaliados = pontos.Count(p => p is not null);
        var nivel = total >= regras.PontosVerde ? NivelVeredito.Verde
            : total >= 0 ? NivelVeredito.Amarelo
            : NivelVeredito.Vermelho;

        var confianca = poucos || avaliados == 0 || baseTendencia.Vinculos.Recorte(d.Anos).Pontos.Count < 3
            ? Confianca.Baixa
            : avaliados == pontos.Count ? Confianca.Alta
            : Confianca.Media;
        if (salto)
        {
            if (confianca == Confianca.Alta) confianca = Confianca.Media;
            avisos.Add("Há um salto concentrado em um único ano. Para os pontos usamos o ritmo típico " +
                       "(a mediana das variações anuais), que não é distorcido por um ano fora da curva.");
        }

        return new Avaliacao(true, new Veredito(nivel, total, confianca, motivos), indicadores, avisos);
    }

    private (int? Pontos, bool Salto) AvaliarTendencia(
        DadosSetor d, SerieEmprego base_, Localidade lugar, List<string> motivos, List<Indicador> indicadores)
    {
        var serie = base_.Vinculos.Recorte(d.Anos);
        var brasil = TendenciaEmprego.ComparaComBrasil(lugar) ? d.Brasil?.Vinculos.Recorte(d.Anos).CalcularCagr() : null;
        if (TendenciaEmprego.ComparaComBrasil(lugar))
        {
            indicadores.Add(Indicador.Informativo("crescimento_anual_emprego_brasil",
                $"Crescimento do emprego no setor por ano no Brasil ({serie.Periodo})", Mapeamento.Percentual(brasil), "%", d.FonteRais));
        }

        const string codigo = "crescimento_anual_emprego";
        var nome = $"Crescimento do emprego no setor por ano {lugar.Em} ({serie.Periodo})";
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
                $"Ritmo típico do emprego no setor por ano {lugar.Em} (mediana)", t.Tipico, "%", d.FonteRais));
        }

        motivos.Add(t.Frase);
        indicadores.Add(new Indicador(codigo, nome, t.Valor, "%", StatusDado.Ok, t.Frase, d.FonteRais, t.Pontos) { Calculo = Calculos.TaxaComposta(serie, "empregos") });
        return (t.Pontos, t.Salto is not null);
    }

    /// <summary>Habitantes para cada emprego formal do setor, comparado com o Brasil.</summary>
    /// <summary>
    /// Estabelecimentos do ramo (IBGE, CEMPRE): quantos existem e como mudaram, o tamanho médio
    /// (pessoas por estabelecimento, contando os donos) e, para quem vende ao morador, habitantes por
    /// estabelecimento comparado com o Brasil — essa última conta pontos.
    /// </summary>
    private int? AvaliarEstabelecimentos(DadosSetor d, List<string> motivos, List<Indicador> indicadores, List<string> avisos)
    {
        if (d.EstabelecimentosLocal is not { Unidades.Ultimo: { } ultimo } local) return null;
        var fonte = d.FonteEstabelecimentos ?? "IBGE – CEMPRE";
        var ano = ultimo.Ano;
        var unidades = ultimo.Valor;
        var inicio = local.Unidades.Primeiro!;

        var frase = $"{Maiuscula(d.Area.Em)} há {Formatar.Numero(unidades)} estabelecimentos desse ramo em {ano}" +
                    (inicio.Ano < ano ? $" (eram {Formatar.Numero(inicio.Valor)} em {inicio.Ano})" : "");
        indicadores.Add(Indicador.Informativo("estabelecimentos", $"Estabelecimentos do ramo {d.Area.Em} ({ano})", unidades, "estabelecimentos", fonte));

        var tamanho = PorEstabelecimento(ValorNoAno(local.PessoalOcupado, ano), unidades);
        var tamanhoBrasil = d.EstabelecimentosBrasil is { Unidades.Ultimo: { } ub } brasilE
            ? PorEstabelecimento(ValorNoAno(brasilE.PessoalOcupado, ub.Ano), ub.Valor) : null;
        if (tamanho is not null)
        {
            frase += $", com {Formatar.Decimal1(tamanho.Value)} pessoas por estabelecimento em média, contando os donos" +
                     (tamanhoBrasil is null ? "" : $" (no Brasil, {Formatar.Decimal1(tamanhoBrasil.Value)})");
            indicadores.Add(Indicador.Informativo("pessoas_por_estabelecimento", $"Pessoas por estabelecimento {d.Area.Em} ({ano})",
                tamanho, "pessoas", fonte) with
            {
                Calculo = $"{Formatar.Numero(ValorNoAno(local.PessoalOcupado, ano)!.Value)} pessoas ocupadas (inclui sócios e donos) ÷ " +
                          $"{Formatar.Numero(unidades)} estabelecimentos em {ano}",
            });
        }
        // Para quem quer abrir um negócio, as lojas e a concorrência vêm antes do emprego no setor.
        motivos.Insert(0, frase + ".");
        avisos.Add($"Estabelecimentos vêm do Cadastro Central de Empresas do IBGE ({ano}): contam unidades com CNPJ; " +
                   "microempreendedores individuais (MEI) sem empregados podem não aparecer.");

        if (d.EhBrasil || !d.Setor.AtendeMoradores) return null;
        if (d.EstabelecimentosBrasil is not { Unidades.Ultimo: { } brasilUltimo }) return null;
        var habitantes = ValorMaisProximo(d.PopulacaoLocal, ano);
        var local1 = PorEmprego(habitantes, unidades);
        var brasil = PorEmprego(ValorMaisProximo(d.PopulacaoBrasil, brasilUltimo.Ano), brasilUltimo.Valor);
        if (local1 is null || brasil is null or 0) return null;

        var relativo = local1.Value / brasil.Value;
        var pontos = relativo >= regras.HabitantesComEspaco ? 1 : relativo <= regras.HabitantesSaturado ? -1 : 0;
        var concorrencia = $"{Maiuscula(d.Area.Em)} há {Formatar.Numero(local1.Value)} habitantes para cada estabelecimento do ramo; " +
                           $"no Brasil, {Formatar.Numero(brasil.Value)}" + pontos switch
                           {
                               1 => ": poucos estabelecimentos para o tamanho da população, o que sugere espaço para um novo negócio.",
                               -1 => ": muitos estabelecimentos para o tamanho da população, então a concorrência tende a ser maior.",
                               _ => ": a quantidade de estabelecimentos é parecida com a média do país.",
                           };
        motivos.Insert(1, concorrencia);
        indicadores.Add(new Indicador("habitantes_por_estabelecimento", $"Habitantes para cada estabelecimento do ramo {d.Area.Em} ({ano})",
            local1, "habitantes", StatusDado.Ok, concorrencia, $"{d.FontePopulacao}; {fonte}", pontos)
        {
            Calculo = $"{Formatar.Numero(habitantes!.Value)} habitantes (estimativa mais próxima de {ano}) ÷ " +
                      $"{Formatar.Numero(unidades)} estabelecimentos em {ano}",
        });
        indicadores.Add(Indicador.Informativo("habitantes_por_estabelecimento_brasil",
            "Habitantes para cada estabelecimento do ramo no Brasil", brasil, "habitantes", fonte));
        return pontos;
    }

    private static decimal? PorEstabelecimento(decimal? pessoas, decimal unidades) =>
        pessoas is null || unidades == 0 ? null : Math.Round(pessoas.Value / unidades, 1);

    /// <param name="pontua">Falso quando a concorrência já é medida por estabelecimento: fica só como informação.</param>
    private int? AvaliarHabitantes(DadosSetor d, int ano, decimal empregos, List<string> motivos, List<Indicador> indicadores, bool pontua = true)
    {
        const string codigo = "habitantes_por_emprego";
        var nome = $"Habitantes para cada emprego formal no setor {d.Area.Em}";
        var fonte = $"{d.FontePopulacao}; {d.FonteRais}";

        var local = PorEmprego(ValorMaisProximo(d.PopulacaoLocal, ano), empregos);
        var brasil = PorEmprego(ValorMaisProximo(d.PopulacaoBrasil, ano), ValorNoAno(d.Brasil?.Vinculos, ano));
        indicadores.Add(Indicador.Informativo("habitantes_por_emprego_brasil",
            "Habitantes para cada emprego formal no setor no Brasil", brasil, "habitantes", fonte));
        if (local is null || brasil is null or 0)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "habitantes", fonte, "Sem a população do lugar ou do Brasil."));
            return null;
        }

        var relativo = local.Value / brasil.Value;
        var pontos = relativo >= regras.HabitantesComEspaco ? 1 : relativo <= regras.HabitantesSaturado ? -1 : 0;
        var frase = $"{Maiuscula(d.Area.Em)} há {Formatar.Numero(local.Value)} habitantes para cada emprego formal no setor; " +
                    $"no Brasil, {Formatar.Numero(brasil.Value)}" + pontos switch
                    {
                        1 => ": o setor é pequeno para o tamanho da população, o que sugere espaço para crescer.",
                        -1 => ": já há muita oferta para o tamanho da população, então a concorrência tende a ser maior.",
                        _ => ": o tamanho do setor é parecido com a média do país.",
                    };

        if (!pontua)
        {
            indicadores.Add(Indicador.Informativo(codigo, nome, local, "habitantes", fonte, frase));
            return null;
        }

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, local, "habitantes", StatusDado.Ok, frase, fonte, pontos)
        {
            Calculo = $"{Formatar.Numero(ValorMaisProximo(d.PopulacaoLocal, ano)!.Value)} habitantes (estimativa do IBGE mais próxima de {ano}) ÷ " +
                      $"{Formatar.Numero(empregos)} empregos formais no setor em {ano}",
        });
        return pontos;
    }

    /// <summary>PIB por habitante (renda que circula no lugar), comparado com o Brasil.</summary>
    private int? AvaliarRenda(DadosSetor d, List<string> motivos, List<Indicador> indicadores)
    {
        const string codigo = "pib_per_capita";
        var fonte = $"{d.FontePib}; {d.FontePopulacao}";
        var ano = d.PibLocal?.Ultimo?.Ano;
        var nome = $"PIB por habitante {d.Area.Em}{(ano is null ? "" : $" ({ano})")}";

        var local = PorHabitante(d.PibLocal, d.PopulacaoLocal);
        var brasil = PorHabitante(d.PibBrasil, d.PopulacaoBrasil);
        indicadores.Add(Indicador.Informativo("pib_per_capita_brasil", "PIB por habitante no Brasil", brasil, "R$", fonte));
        if (local is null || brasil is null or 0)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "R$", fonte, "Sem o PIB ou a população do lugar."));
            return null;
        }

        var relativo = local.Value / brasil.Value;
        var pontos = relativo >= regras.RendaAlta ? 1 : relativo <= regras.RendaBaixa ? -1 : 0;
        var frase = $"O PIB por habitante {d.Area.Em} é de {Formatar.DinheiroInteiro(local.Value)} por ano ({ano}); " +
                    $"no Brasil, {Formatar.DinheiroInteiro(brasil.Value)}" + pontos switch
                    {
                        1 => ": há mais renda circulando para o consumo.",
                        -1 => ": há menos renda circulando para o consumo.",
                        _ => ": a renda é parecida com a média do país.",
                    };

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, local, "R$", StatusDado.Ok, frase, fonte, pontos)
        {
            Calculo = $"PIB de {ano} ({Formatar.DinheiroInteiro(d.PibLocal!.Ultimo!.Valor)}) ÷ " +
                      $"{Formatar.Numero(ValorMaisProximo(d.PopulacaoLocal, ano!.Value)!.Value)} habitantes (estimativa mais próxima de {ano})",
        });
        return pontos;
    }

    /// <summary>Quociente locacional do setor (para setores que vendem para fora).</summary>
    private int? AvaliarConcentracao(
        DadosSetor d, int ano, decimal volume, bool encolhendo, List<string> motivos, List<Indicador> indicadores)
    {
        const string codigo = "quociente_locacional";
        var nome = $"Concentração do setor {d.Area.Em} vs. Brasil (Brasil = 1)";
        var ql = QuocienteLocacional(volume, ValorNoAno(d.TotalLocal?.Vinculos, ano),
            ValorNoAno(d.Brasil?.Vinculos, ano), ValorNoAno(d.TotalBrasil?.Vinculos, ano));
        if (ql is null)
        {
            indicadores.Add(Indicador.SemDado(codigo, nome, "índice", d.FonteRais, $"Faltam os totais {d.Area.DoTipo} ou do Brasil."));
            return null;
        }

        var valor = Math.Round(ql.Value, 2);
        var sujeito = Maiuscula(d.Area.Tipo);
        var polo = valor >= regras.QuocientePolo;
        var pontos = polo ? (encolhendo ? 0 : 1) : valor < regras.QuocienteRaro ? -1 : 0;
        var frase = polo && encolhendo
            ? $"{sujeito} concentra {Formatar.Decimal1(valor)}× mais empregos nesse setor que a média do Brasil, mas eles estão diminuindo."
            : polo
            ? $"{sujeito} concentra {Formatar.Decimal1(valor)}× mais empregos nesse setor que a média do Brasil: " +
              "é um polo, com fornecedores e mão de obra experiente por perto."
            : valor < regras.QuocienteRaro
                ? $"O setor é pouco presente {d.Area.Em} em comparação com o Brasil: menos fornecedores e mão de obra experiente por perto."
                : $"{sujeito} tem esse setor em proporção parecida com a do Brasil.";

        motivos.Add(frase);
        indicadores.Add(new Indicador(codigo, nome, valor, "índice", StatusDado.Ok, frase, d.FonteRais, pontos)
        {
            Calculo = Calculos.Quociente(volume, ValorNoAno(d.TotalLocal?.Vinculos, ano)!.Value,
                ValorNoAno(d.Brasil?.Vinculos, ano)!.Value, ValorNoAno(d.TotalBrasil?.Vinculos, ano)!.Value, d.Area.DoTipo, ano),
        });
        return pontos;
    }

    /// <summary>
    /// A estimativa de população não tem todos os anos (ex.: 2022 e 2023, anos do Censo):
    /// usa o ano pedido ou o mais próximo dele.
    /// </summary>
    private static decimal? ValorMaisProximo(SerieTemporal? serie, int ano) =>
        serie is null || serie.Vazia ? null : serie.Pontos.MinBy(p => Math.Abs(p.Ano - ano))!.Valor;

    private static decimal? PorEmprego(decimal? populacao, decimal? empregos) =>
        populacao is null || empregos is null or 0 ? null : Math.Round(populacao.Value / empregos.Value);

    /// <summary>PIB do último ano publicado ÷ população do mesmo ano (ou do mais próximo).</summary>
    private static decimal? PorHabitante(SerieTemporal? pib, SerieTemporal? populacao)
    {
        if (pib?.Ultimo is not { } ultimo) return null;
        var pessoas = ValorMaisProximo(populacao, ultimo.Ano);
        return pessoas is null or 0 ? null : Math.Round(ultimo.Valor / pessoas.Value);
    }

    private static string Maiuscula(string texto) => texto.Length == 0 ? texto : char.ToUpper(texto[0]) + texto[1..];
}
