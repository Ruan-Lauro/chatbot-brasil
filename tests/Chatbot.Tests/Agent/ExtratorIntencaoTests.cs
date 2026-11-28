using Chatbot.Api.Agent;
using NSubstitute;

namespace Chatbot.Tests.Agent;

public class ExtratorIntencaoTests
{
    private readonly IModeloLinguagem _modelo = Substitute.For<IModeloLinguagem>();

    private void ModeloResponde(string texto) =>
        _modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo(texto, 100, 50, TimeSpan.FromSeconds(1)));

    private Task<IntencaoExtraida?> Extrair(string pergunta) => new ExtratorIntencao(_modelo).ExtrairAsync(pergunta);

    [Fact]
    public async Task Le_o_JSON_devolvido_pela_IA()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Juiz de Fora","uf":"mg","anos":8}""");

        var intencao = await Extrair("Vale a pena ser técnico de enfermagem em Juiz de Fora?");

        Assert.NotNull(intencao);
        Assert.Equal(TipoIntencao.Carreira, intencao.Tipo);
        Assert.Equal(["Técnico de enfermagem"], intencao.Ocupacoes);
        Assert.Equal("Juiz de Fora", intencao.Municipio);
        Assert.Equal("MG", intencao.Uf);
        Assert.Equal(8, intencao.Anos);
    }

    [Fact]
    public async Task Envia_um_esquema_JSON_para_a_IA_responder_no_formato_certo()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":[],"municipio":null,"uf":null,"anos":null}""");

        await Extrair("qualquer");

        await _modelo.Received(1).GerarAsync(
            Arg.Is<PedidoModelo>(p => p.Esquema.HasValue && p.Mensagens.Single().Texto == "qualquer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Negocio_sem_negocio_nem_CNPJ_mas_com_profissao_vira_carreira()
    {
        // Avaliação: "Está contratando operador de caixa em Fortaleza agora?" virou "negócio" sem setor.
        ModeloResponde("""{"intencao":"negocio","ocupacoes":["operador de caixa"],"setor":null,"municipio":"Fortaleza","uf":"CE","anos":null}""");

        var intencao = await Extrair("Está contratando operador de caixa em Fortaleza agora?");

        Assert.Equal(TipoIntencao.Carreira, intencao!.Tipo);
    }

    [Fact]
    public async Task Negocio_com_nome_popular_na_pergunta_continua_negocio()
    {
        ModeloResponde("""{"intencao":"negocio","ocupacoes":["padeiro"],"setor":null,"municipio":"Picos","uf":"PI","anos":null}""");

        var intencao = await Extrair("Vale a pena abrir uma padaria em Picos?");

        Assert.Equal(TipoIntencao.Negocio, intencao!.Tipo);
    }

    [Fact]
    public async Task Anos_citados_na_pergunta_sao_lidos_pelo_codigo_e_nao_pela_conta_da_IA()
    {
        // Caso real: "De 2020 a 2026" → a IA calculou anos = 6, e a análise foi de 2019 a 2025.
        ModeloResponde("""{"intencao":"carreira","ocupacoes":["desenvolvedor"],"municipio":null,"uf":null,"anos":6}""");

        var intencao = await Extrair("De 2020 a 2026 o mercado de desenvolvedor cresceu ou diminui no Brasil?");

        Assert.Equal(2020, intencao!.Desde);
        Assert.Equal(2026, intencao.Ate);
    }

    [Fact]
    public async Task Quando_a_IA_esquece_o_periodo_o_codigo_le_da_pergunta()
    {
        // Caso real: o qwen3.5:4b devolveu anos = null para "últimos 10 anos".
        ModeloResponde(Fixtures_ExtracaoReal());

        var intencao = await Extrair("to pensando em trabalhar de moço do caixa no mercado la em BH, compensa? olha os ultimos 10 anos");

        Assert.Equal(10, intencao!.Anos);
        Assert.Equal("Belo Horizonte", intencao.Municipio);
    }

    [Fact]
    public async Task Sem_periodo_em_lugar_nenhum_usa_5_anos()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":["Enfermeiro"],"municipio":"Recife","uf":"PE","anos":null}""");

        Assert.Equal(5, (await Extrair("Vale a pena ser enfermeiro em Recife?"))!.Anos);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(40, 15)]
    public async Task Periodo_fora_do_limite_e_ajustado(int anosDaIa, int esperado)
    {
        ModeloResponde($$"""{"intencao":"carreira","ocupacoes":["Enfermeiro"],"municipio":"Recife","uf":"PE","anos":{{anosDaIa}}}""");

        Assert.Equal(esperado, (await Extrair("x"))!.Anos);
    }

    [Fact]
    public async Task Aceita_JSON_dentro_de_bloco_de_codigo_e_limpa_as_ocupacoes()
    {
        ModeloResponde("""
            Claro! ```json
            {"intencao":"carreira","ocupacoes":[" Operador de caixa ","","operador de caixa","Caixa","Repositor"],"municipio":"","uf":"Minas","anos":5}
            ```
            """);

        var intencao = await Extrair("x");

        Assert.Equal(["Operador de caixa", "Caixa", "Repositor"], intencao!.Ocupacoes);
        Assert.Null(intencao.Municipio);
        Assert.Null(intencao.Uf); // só sigla de 2 letras é aceita
    }

    [Theory]
    [InlineData("negocio", TipoIntencao.Negocio)]
    [InlineData("fora_do_escopo", TipoIntencao.ForaDoEscopo)]
    [InlineData("outra coisa", TipoIntencao.ForaDoEscopo)]
    public async Task Reconhece_o_tipo_de_pergunta(string valor, TipoIntencao esperado)
    {
        ModeloResponde($$"""{"intencao":"{{valor}}","ocupacoes":[],"municipio":null,"uf":null,"anos":null}""");

        Assert.Equal(esperado, (await Extrair("x"))!.Tipo);
    }

    [Theory]
    [InlineData("não sei responder")]
    [InlineData("{ quebrado")]
    [InlineData("")]
    public async Task Resposta_que_nao_e_JSON_devolve_null(string texto)
    {
        ModeloResponde(texto);

        Assert.Null(await Extrair("x"));
    }

    private static string Fixtures_ExtracaoReal()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(Apoio.Fixtures.Ler("ollama_extracao.json"));
        return doc.RootElement.GetProperty("message").GetProperty("content").GetString()!;
    }

    [Theory]
    [InlineData("nordeste", "Nordeste")]
    [InlineData("centro_oeste", "Centro-Oeste")]
    [InlineData("Sul", "Sul")]
    public async Task Le_a_regiao_e_normaliza_o_nome(string daIa, string esperado)
    {
        ModeloResponde($$"""{"intencao":"carreira","ocupacoes":["Enfermeiro"],"municipio":null,"uf":null,"regiao":"{{daIa}}","anos":null}""");

        Assert.Equal(esperado, (await Extrair("Vale a pena ser enfermeiro?"))!.Regiao);
    }

    [Fact]
    public async Task Regiao_inventada_vira_nula()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":["Enfermeiro"],"municipio":null,"uf":null,"regiao":"litoral","anos":null}""");

        Assert.Null((await Extrair("Vale a pena ser enfermeiro?"))!.Regiao);
    }

    [Fact]
    public async Task Esquema_pede_a_regiao()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":[],"municipio":null,"uf":null,"regiao":null,"anos":null}""");

        await Extrair("qualquer");

        await _modelo.Received(1).GerarAsync(
            Arg.Is<PedidoModelo>(p => p.Esquema!.Value.GetProperty("properties").ToString().Contains("\"regiao\"")),
            Arg.Any<CancellationToken>());
    }

    // ---- Fase 4: negócio ----

    [Fact]
    public async Task Le_o_tipo_de_negocio()
    {
        ModeloResponde("""{"intencao":"negocio","ocupacoes":[],"setor":" padaria ","municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");

        var intencao = await Extrair("Vale a pena abrir uma padaria em Juiz de Fora?");

        Assert.Equal(TipoIntencao.Negocio, intencao!.Tipo);
        Assert.Equal("padaria", intencao.Setor);
    }

    [Fact]
    public async Task Pergunta_com_CNPJ_e_sempre_sobre_negocio()
    {
        ModeloResponde("""{"intencao":"carreira","ocupacoes":[],"setor":null,"municipio":null,"uf":null,"regiao":null,"anos":null}""");

        var intencao = await Extrair("Como está o mercado da empresa 11.222.333/0001-81?");

        Assert.Equal(TipoIntencao.Negocio, intencao!.Tipo);
        Assert.Equal("11222333000181", intencao.Cnpj);
    }

    [Fact]
    public async Task Esquema_pede_o_setor()
    {
        ModeloResponde("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":null,"uf":null,"regiao":null,"anos":null}""");

        await Extrair("x");

        await _modelo.Received().GerarAsync(
            Arg.Is<PedidoModelo>(p => p.Esquema!.Value.ToString().Contains("\"setor\"")), Arg.Any<CancellationToken>());
    }
}
