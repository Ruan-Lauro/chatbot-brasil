using System.Text;
using Chatbot.Api.Integrations.Caged;

namespace Chatbot.Tests.Integrations;

/// <summary>Amostras com linhas reais dos microdados do Novo CAGED de outubro de 2025 (UTF-8, separador ";").</summary>
public class LeitorCagedTests
{
    private static StreamReader Abrir(string arquivo) =>
        new(Path.Combine(AppContext.BaseDirectory, "Fixtures", arquivo), Encoding.UTF8);

    private static CagedLido Ler(string arquivo = "caged_mov_202510_amostra.txt", TipoArquivoCaged tipo = TipoArquivoCaged.Movimentacao)
    {
        using var leitor = Abrir(arquivo);
        return LeitorCaged.Ler(leitor, tipo);
    }

    [Fact]
    public void Soma_admissoes_e_desligamentos_por_mes_cidade_e_familia_CBO()
    {
        var juizDeFora = Ler().PorFamilia.Single(t => t.Municipio == "313670" && t.Codigo == "3222");

        Assert.Equal(202510, juizDeFora.Competencia);
        Assert.Equal("31", juizDeFora.Uf);
        Assert.Equal(8, juizDeFora.Admissoes);
        Assert.Equal(4, juizDeFora.Desligamentos);
        Assert.Equal(4, Ler().PorFamilia.Single(t => t.Municipio == "220800" && t.Codigo == "3222").Admissoes);
    }

    [Fact]
    public void Soma_tambem_por_classe_CNAE_de_5_digitos()
    {
        var padarias = Ler().PorClasse.Single(t => t.Municipio == "313670" && t.Codigo == "47211");

        Assert.Equal(5, padarias.Admissoes);
        Assert.Equal(1, padarias.Desligamentos);
    }

    [Fact]
    public void Codigos_que_perderam_o_zero_a_esquerda_sao_corrigidos()
    {
        // CBO "10105" é 010105 (Forças Armadas); subclasse "151201" é 0151201 (curtimento de couro).
        var lido = Ler();

        Assert.Contains(lido.PorFamilia, t => t.Municipio == "330250" && t.Codigo == "0101" && t.Admissoes == 1);
        Assert.Contains(lido.PorClasse, t => t.Municipio == "999999" && t.Codigo == "01512");
    }

    [Fact]
    public void Movimentacao_sem_municipio_fica_com_codigo_999999_e_entra_so_no_Brasil()
    {
        Assert.Contains(Ler().PorFamilia, t => t.Municipio == "999999" && t.Uf == "99");
    }

    [Fact]
    public void Declaracao_fora_do_prazo_fica_no_mes_em_que_a_movimentacao_aconteceu()
    {
        var lido = Ler("caged_for_202510_amostra.txt", TipoArquivoCaged.ForaDoPrazo);

        Assert.Contains(lido.PorClasse, t => t.Competencia == 202509 && t.Municipio == "355030" && t.Admissoes == 1);
        Assert.Contains(lido.PorClasse, t => t.Competencia == 202410);
    }

    [Fact]
    public void Exclusao_desconta_o_que_tinha_sido_declarado()
    {
        var lido = Ler("caged_exc_202510_amostra.txt", TipoArquivoCaged.Exclusao);

        var saoPaulo = lido.PorFamilia.Single(t => t.Municipio == "355030");
        Assert.Equal(-1, saoPaulo.Admissoes);
        Assert.Equal(0, saoPaulo.Desligamentos);
        Assert.Equal(-1, lido.PorFamilia.Single(t => t.Municipio == "410690").Desligamentos);
    }

    [Fact]
    public void Arquivo_que_nao_e_do_CAGED_e_recusado()
    {
        using var leitor = new StringReader("ano;uf;curso\n2024;PI;Enfermagem\n");

        Assert.Throws<InvalidDataException>(() => LeitorCaged.Ler(leitor, TipoArquivoCaged.Movimentacao));
    }

    [Theory]
    [InlineData("CAGEDMOV202510.7z", TipoArquivoCaged.Movimentacao)]
    [InlineData("CAGEDFOR202609.7z", TipoArquivoCaged.ForaDoPrazo)]
    [InlineData("cagedexc202601.7z", TipoArquivoCaged.Exclusao)]
    [InlineData("Leia-me.txt", null)]
    public void Tipo_vem_do_nome_do_arquivo(string nome, TipoArquivoCaged? tipo) => Assert.Equal(tipo, LeitorCaged.TipoDoArquivo(nome));
}
