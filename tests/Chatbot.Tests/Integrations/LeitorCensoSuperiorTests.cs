using System.Text;
using Chatbot.Api.Integrations.Inep;

namespace Chatbot.Tests.Integrations;

/// <summary>Amostras com linhas reais dos microdados do Censo da Educação Superior 2024 (Latin-1, separador ";").</summary>
public class LeitorCensoSuperiorTests
{
    private static StreamReader Abrir(string arquivo) =>
        new(Path.Combine(AppContext.BaseDirectory, "Fixtures", arquivo), Encoding.Latin1);

    private static CensoSuperiorLido Ler()
    {
        using var ies = Abrir("inep_ies_amostra.csv");
        var instituicoes = LeitorCensoSuperior.LerInstituicoes(ies);
        using var cursos = Abrir("inep_cursos_amostra.csv");
        return LeitorCensoSuperior.LerCursos(cursos, instituicoes);
    }

    [Fact]
    public void Aceita_a_coluna_do_curso_com_o_nome_usado_em_2020()
    {
        using var ies = Abrir("inep_ies_amostra.csv");
        var instituicoes = LeitorCensoSuperior.LerInstituicoes(ies);
        using var original = Abrir("inep_cursos_amostra.csv");
        var texto = original.ReadToEnd();
        var fim = texto.IndexOf((char)10);
        using var cursos2020 = new StringReader(texto[..fim].Replace("CO_CINE_ROTULO;", "CO_CINE_ROTULO2;") + texto[fim..]);

        var censo = LeitorCensoSuperior.LerCursos(cursos2020, instituicoes);

        Assert.Equal(243, censo.Formados.Single(f => f.Uf == "PI" && f.Cine == "0913E01").Concluintes);
    }

    [Fact]
    public void Codigo_CINE_de_antes_de_2024_e_gravado_com_o_codigo_atual()
    {
        using var ies = Abrir("inep_ies_amostra.csv");
        var instituicoes = LeitorCensoSuperior.LerInstituicoes(ies);
        using var original = Abrir("inep_cursos_amostra.csv");
        using var antigo = new StringReader(original.ReadToEnd().Replace("0913E01", "0615S02"));

        var censo = LeitorCensoSuperior.LerCursos(antigo, instituicoes);

        Assert.Equal(243, censo.Formados.Single(f => f.Uf == "PI" && f.Cine == "0613S01").Concluintes);
        Assert.DoesNotContain(censo.Formados, f => f.Cine == "0615S02");
    }

    [Fact]
    public void Divide_a_linha_respeitando_aspas()
    {
        var campos = LeitorCensoSuperior.DividirLinha("2024;\"FACULDADE \"\"MINISTRO\"\"; CENTRO\";\"\"\"0913E01\"\"\";5");

        Assert.Equal(["2024", "FACULDADE \"MINISTRO\"; CENTRO", "\"0913E01\"", "5"], campos);
    }

    [Theory]
    [InlineData("UNIVERSIDADE FEDERAL DO PIAUÍ", "Universidade Federal do Piauí")]
    [InlineData("INSTITUTO FEDERAL DE EDUCAÇÃO, CIÊNCIA E TECNOLOGIA DO PIAUÍ", "Instituto Federal de Educação, Ciência e Tecnologia do Piauí")]
    [InlineData("Sistemas De Informação", "Sistemas de Informação")]
    public void Nome_proprio_sem_caixa_alta(string entrada, string esperado)
    {
        Assert.Equal(esperado, LeitorCensoSuperior.NomeProprio(entrada));
    }

    [Fact]
    public void Le_o_nome_e_a_sigla_das_instituicoes()
    {
        using var ies = Abrir("inep_ies_amostra.csv");

        var instituicoes = LeitorCensoSuperior.LerInstituicoes(ies);

        Assert.Equal("Universidade Federal do Piauí (UFPI)", instituicoes["5"]);
        Assert.Equal("Universidade Estadual do Piauí (UESPI)", instituicoes["756"]);
        Assert.Contains(instituicoes.Values, n => n.Contains("Ministro Ralph Biasi")); // linha com ";" e aspas
    }

    [Fact]
    public void Soma_os_formados_por_estado_e_curso_incluindo_ensino_a_distancia()
    {
        var censo = Ler();

        Assert.Equal(2024, censo.Ano);
        var enfermagemPi = censo.Formados.Single(f => f.Uf == "PI" && f.Cine == "0913E01");
        Assert.Equal(243, enfermagemPi.Concluintes); // Barras 11 + Floriano 40 + Parnaíba 18 + Picos 99 + Teresina 75
        Assert.Equal("Enfermagem", enfermagemPi.NomeCurso);
        Assert.Equal(216, censo.Formados.Single(f => f.Uf == "MG" && f.Cine == "0913E01").Concluintes);
    }

    [Fact]
    public void Curso_sequencial_nao_e_graduacao_e_fica_de_fora()
    {
        Assert.DoesNotContain(Ler().Formados, f => f.Cine == "0412G01");
    }

    [Fact]
    public void Curso_sem_municipio_entra_so_no_total_do_Brasil()
    {
        var semUf = Ler().Formados.Single(f => f.Uf == "");

        Assert.Equal("0413A01", semUf.Cine);
    }

    [Fact]
    public void Guarda_os_cursos_publicos_e_gratuitos_com_a_instituicao()
    {
        var publicosPicos = Ler().Publicos.Where(p => p.CodigoMunicipio == "2208007").ToList();

        Assert.Contains(publicosPicos, p => p.Cine == "0913E01" && p.Instituicao == "Universidade Federal do Piauí (UFPI)" && p.Presencial);
        Assert.Contains(publicosPicos, p => p.Cine == "0913E01" && p.Instituicao.Contains("UESPI"));
        Assert.Contains(publicosPicos, p => p.Cine == "0421D01" && p.Instituicao.Contains("UESPI"));
        Assert.Equal(3, publicosPicos.Count); // os de rede privada ficam de fora
    }

    [Fact]
    public void Curso_de_rede_publica_que_cobra_mensalidade_nao_conta_como_gratuito()
    {
        // Adamantina (SP): faculdade municipal, rede pública, mas não gratuita.
        Assert.DoesNotContain(Ler().Publicos, p => p.CodigoMunicipio == "3500105");
    }
}
