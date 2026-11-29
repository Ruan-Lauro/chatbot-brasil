using Chatbot.Api.Agent;
using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Chatbot.Tests.Agent;

public class AgenteChatTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");
    private static readonly Ocupacao Enfermagem = new("3222", "Técnicos e auxiliares de enfermagem");

    private readonly IModeloLinguagem _modelo = Substitute.For<IModeloLinguagem>();
    private readonly IRepositorioReferencia _repositorio = Substitute.For<IRepositorioReferencia>();
    private readonly IAnaliseCarreiraService _analise = Substitute.For<IAnaliseCarreiraService>();
    private readonly IAnaliseSetorService _setor = Substitute.For<IAnaliseSetorService>();
    private readonly IAnaliseEmpresaService _empresa = Substitute.For<IAnaliseEmpresaService>();
    private static readonly Setor Padaria = new("47211", "Comércio varejista de produtos de padaria", "G");

    private const string TextoBom =
        "Sim, vale a pena. O emprego cresce 4,9% ao ano em Juiz de Fora e o salário de R$ 3.448,52 fica 12,6% acima da média.";

    public AgenteChatTests()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");
        IaRedige(TextoBom);
        _repositorio.BuscarMunicipiosAsync("Juiz de Fora", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([JuizDeFora]);
        _repositorio.BuscarOcupacoesAsync("Técnico de enfermagem", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(Enfermagem, "Técnico de enfermagem")]);
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));
    }

    private void IaExtrai(string json) =>
        _modelo.GerarAsync(Arg.Is<PedidoModelo>(p => p.Esquema.HasValue), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo(json, 100, 50, TimeSpan.FromSeconds(1)));

    private void IaRedige(string texto) =>
        _modelo.GerarAsync(Arg.Is<PedidoModelo>(p => !p.Esquema.HasValue), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo(texto, 300, 120, TimeSpan.FromSeconds(1)));

    private static AnaliseCarreiraResponse Analise(bool comDados = true) => new(
        new OcupacaoDto("3222", Enfermagem.Nome),
        new LocalDto("municipio", "3136702", "Juiz de Fora (MG)"),
        comDados,
        comDados
            ? new VereditoDto("verde", "Boa aposta", 4, "alta",
                ["Empregos crescendo 4,9% ao ano em Juiz de Fora (MG) (abaixo do Brasil: 5,3%).",
                 "Salário 12,6% acima da média da cidade (R$ 3.448,52)."])
            : null,
        comDados ? [new IndicadorDto("empregos_formais", "Empregos formais em Juiz de Fora (MG) (2025)", 5958, "vínculos", "ok", null, "RAIS")] : [],
        [],
        [new FonteDto("RAIS (Ministério do Trabalho) via DataViva", "2020–2025", DateTimeOffset.UnixEpoch, false)],
        ["A RAIS conta só empregos formais."],
        comDados ? null : new SugestaoDto("Sem vínculos formais.", ["Perfil da cidade"], "Como está o emprego de [ocupação] em [cidade]?"));

    private readonly IFonteMomento _momento = Substitute.For<IFonteMomento>();

    private AgenteChat Criar() => new(
        new ExtratorIntencao(_modelo), new RedatorResposta(_modelo), _repositorio, _analise, NullLogger<AgenteChat>.Instance,
        analiseSetor: _setor, analiseEmpresa: _empresa, momento: _momento);

    private async Task<ChatResponse> Perguntar(string pergunta = "Vale a pena ser técnico de enfermagem em Juiz de Fora?")
    {
        var resultado = await Criar().ResponderAsync(new ChatRequest { Pergunta = pergunta });
        Assert.Equal(StatusServico.Ok, resultado.Status);
        return resultado.Valor!;
    }

    [Fact]
    public async Task Fluxo_completo_entende_analisa_e_explica_com_texto_da_IA()
    {
        var resposta = await Perguntar();

        Assert.True(resposta.DadosSuficientes);
        Assert.True(resposta.TextoGeradoPorIa);
        Assert.Equal(TextoBom, resposta.Resposta);
        Assert.Equal("verde", resposta.Veredito!.Nivel);
        Assert.Equal("3222", resposta.Entendimento!.CboFamilia);
        Assert.Equal("3136702", resposta.Entendimento.CodigoMunicipio);
        Assert.Equal(5, resposta.Entendimento.Anos);
        Assert.Contains(resposta.Avisos, a => a.Contains("não é recomendação"));
        await _analise.Received(1).ObterAsync("3222",
            Arg.Is<AnaliseQuery>(q => q.Municipio == "3136702" && q.Anos == 5), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IA_que_inventa_numero_e_substituida_pelo_texto_padrao()
    {
        IaRedige("Vale muito a pena: são 9.999 vagas abertas e salário de R$ 7.000.");

        var resposta = await Perguntar();

        Assert.False(resposta.TextoGeradoPorIa);
        Assert.DoesNotContain("9.999", resposta.Resposta);
        Assert.Contains("Boa aposta", resposta.Resposta);
        Assert.Contains("4,9% ao ano", resposta.Resposta);
    }

    [Fact]
    public async Task IA_fora_do_ar_na_redacao_ainda_responde_com_texto_padrao()
    {
        _modelo.GerarAsync(Arg.Is<PedidoModelo>(p => !p.Esquema.HasValue), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ModeloIndisponivelException("caiu"));

        var resposta = await Perguntar();

        Assert.False(resposta.TextoGeradoPorIa);
        Assert.NotNull(resposta.Veredito);
    }

    [Fact]
    public async Task IA_fora_do_ar_na_extracao_e_indisponivel()
    {
        _modelo.GerarAsync(Arg.Is<PedidoModelo>(p => p.Esquema.HasValue), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ModeloIndisponivelException("caiu"));

        var resultado = await Criar().ResponderAsync(new ChatRequest { Pergunta = "Vale a pena ser enfermeiro em Recife?" });

        Assert.Equal(StatusServico.Indisponivel, resultado.Status);
        Assert.Contains("/analise", resultado.Mensagem);
    }

    [Fact]
    public async Task Pergunta_fora_do_assunto_responde_com_sugestao_sem_gastar_outra_chamada_da_IA()
    {
        IaExtrai("""{"intencao":"fora_do_escopo","ocupacoes":[],"municipio":null,"uf":null,"anos":null}""");

        var resposta = await Perguntar("Qual a receita de bolo de cenoura?");

        Assert.False(resposta.DadosSuficientes);
        Assert.NotNull(resposta.Sugestao);
        await _modelo.Received(1).GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>());
    }

    // ---- Fase 4: negócio e CNPJ ----

    private const string TextoNegocio =
        "Depende. O setor cresce 1,6% ao ano em Juiz de Fora (MG), mas há 291 habitantes por emprego, contra 756 no Brasil.";

    private static AnaliseSetorResponse AnaliseSetor() => new(
        new SetorDto("47211", Padaria.Nome, "G"),
        new LocalDto("municipio", "3136702", "Juiz de Fora (MG)"),
        true,
        new VereditoDto("amarelo", "Depende", 0, "alta",
            ["Empregos crescendo 1,6% ao ano em Juiz de Fora (MG), igual à média do Brasil (1,6% ao ano).",
             "Em Juiz de Fora (MG) há 291 habitantes para cada emprego formal no setor; no Brasil, 756: já há muita oferta."]),
        [], [], [new FonteDto("RAIS", "2020–2025", DateTimeOffset.UnixEpoch, false)],
        ["A RAIS conta só empregos formais.", "Análise educativa do mercado do setor; não é recomendação de investimento."], null);

    private void NegocioConfigurado(string setor = "padaria")
    {
        IaExtrai($$"""{"intencao":"negocio","ocupacoes":[],"setor":"{{setor}}","municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        IaRedige(TextoNegocio);
        _repositorio.BuscarSetoresAsync("padaria", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new SetorEncontrado(Padaria, "Padaria e confeitaria com predominância de revenda")]);
        _setor.ObterAsync("47211", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor()));
    }

    [Fact]
    public async Task Pergunta_de_negocio_analisa_o_mercado_do_setor_na_cidade()
    {
        NegocioConfigurado();

        var resposta = await Perguntar("Vale a pena abrir uma padaria em Juiz de Fora?");

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal(TextoNegocio, resposta.Resposta);
        Assert.Equal("amarelo", resposta.Veredito!.Nivel);
        Assert.Equal("negocio", resposta.Entendimento!.Intencao);
        Assert.Equal("47211", resposta.Entendimento.CnaeClasse);
        Assert.Equal(Padaria.Nome, resposta.Entendimento.Setor);
        Assert.Contains(resposta.Avisos, a => a.Contains("não é recomendação de investimento"));
        await _setor.Received(1).ObterAsync("47211", Arg.Is<AnaliseQuery>(q => q.Municipio == "3136702"), Arg.Any<CancellationToken>());
        await _analise.DidNotReceive().ObterAsync(Arg.Any<string>(), Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Negocio_nao_mostra_ocupacao_nem_repete_o_aviso_de_investimento()
    {
        // Caso real: "abrir uma Padaria em Picos" — a IA devolveu ocupacoes ["Padrao"] junto com o setor.
        NegocioConfigurado();
        IaExtrai("""{"intencao":"negocio","ocupacoes":["Padrao"],"setor":"padaria","municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");

        var resposta = await Perguntar("Vale a pena abrir uma padaria em Juiz de Fora?");

        Assert.Null(resposta.Entendimento!.Ocupacao);
        Assert.Single(resposta.Avisos, a => a.Contains("recomendação"));
    }

    [Fact]
    public async Task Redacao_de_negocio_usa_o_prompt_proprio_e_os_fatos_do_setor()
    {
        NegocioConfigurado();

        await Perguntar("Vale a pena abrir uma padaria em Juiz de Fora?");

        await _modelo.Received(1).GerarAsync(Arg.Is<PedidoModelo>(p => !p.Esquema.HasValue
            && p.Sistema.Contains("negócio")
            && p.Mensagens[0].Texto.Contains("Setor: Comércio varejista de produtos de padaria")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Negocio_sem_tipo_de_negocio_pergunta_qual()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");

        var resposta = await Perguntar("Vale a pena abrir um negócio em Juiz de Fora?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("Qual tipo de negócio", resposta.Resposta);
    }

    [Fact]
    public async Task Negocio_com_nome_popular_que_a_IA_nao_passou_usa_a_lista_de_nomes()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        _repositorio.ObterSetorAsync("47717", Arg.Any<CancellationToken>())
            .Returns(new Setor("47717", "Comércio varejista de produtos farmacêuticos", "G"));
        _setor.ObterAsync("47717", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor()));

        await Perguntar("Vale a pena abrir uma farmácia em Juiz de Fora?");

        await _setor.Received(1).ObterAsync("47717", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Setor_que_a_IA_descreveu_diferente_do_catalogo_usa_o_nome_popular_da_pergunta()
    {
        // Caso real: "abrir uma empresa de construir software em Picos" → setor "empresa de construção de software".
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":"empresa de construção de software","municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        IaRedige(TextoNegocio);
        _repositorio.ObterSetorAsync("62015", Arg.Any<CancellationToken>())
            .Returns(new Setor("62015", "Desenvolvimento de programas de computador sob encomenda", "J"));
        _setor.ObterAsync("62015", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor()));

        await Perguntar("Vale a pena abrir uma empresa de construir software em Juiz de Fora?");

        await _setor.Received(1).ObterAsync("62015", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Setor_que_nao_existe_no_catalogo_avisa()
    {
        NegocioConfigurado(setor: "nave espacial");

        var resposta = await Perguntar("Vale a pena abrir uma fábrica de naves espaciais em Juiz de Fora?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("nave espacial", resposta.Resposta);
        Assert.Single(resposta.Avisos, a => a.Contains("recomendação"));
    }

    [Fact]
    public async Task Pergunta_com_CNPJ_analisa_o_mercado_da_empresa()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":null,"uf":null,"regiao":null,"anos":null}""");
        IaRedige(TextoNegocio);
        var empresa = new EmpresaDto("11.222.333/0001-81", "PADARIA EXEMPLO LTDA", null, "ATIVA", "4721102",
            "Padaria e confeitaria com predominância de revenda", "JUIZ DE FORA", "MG", "MICRO EMPRESA", new DateOnly(2015, 3, 10));
        _empresa.ObterAsync("11222333000181", Arg.Any<CancellationToken>()).Returns(ResultadoServico<AnaliseEmpresaResponse>.Ok(
            new AnaliseEmpresaResponse(empresa, AnaliseSetor(), [AnaliseEmpresaService.AvisoEmpresa])));

        var resposta = await Perguntar("Como está o mercado da empresa 11.222.333/0001-81?");

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal("47211", resposta.Entendimento!.CnaeClasse);
        Assert.Contains(resposta.Avisos, a => a.Contains("LGPD"));
        await _modelo.Received(1).GerarAsync(Arg.Is<PedidoModelo>(p => !p.Esquema.HasValue
            && p.Mensagens[0].Texto.Contains("PADARIA EXEMPLO LTDA")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CNPJ_de_empresa_grande_compara_o_setor_na_cidade_com_o_Brasil()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":null,"uf":null,"regiao":null,"anos":null}""");
        IaRedige("Juiz de Fora (MG) e Brasil estão parecidos. Empregos crescendo 1,6% ao ano em Juiz de Fora (MG), e 291 habitantes por emprego.");
        var empresa = new EmpresaDto("11.222.333/0001-81", "GRANDE VAREJO SA", null, "ATIVA", "4721102",
            "Padaria e confeitaria", "JUIZ DE FORA", "MG", "DEMAIS", new DateOnly(1990, 1, 1));
        var brasil = AnaliseSetor() with { Local = new LocalDto("brasil", "", "Brasil") };
        _empresa.ObterAsync("11222333000181", Arg.Any<CancellationToken>()).Returns(ResultadoServico<AnaliseEmpresaResponse>.Ok(
            new AnaliseEmpresaResponse(empresa, AnaliseSetor(), [AnaliseEmpresaService.AvisoEmpresa], brasil)));

        var resposta = await Perguntar("Como está o mercado do CNPJ 11.222.333/0001-81?");

        Assert.Equal(["Juiz de Fora (MG)", "Brasil"], resposta.Comparacao!.Select(c => c.Local.Nome));
        Assert.Equal("47211", resposta.Entendimento!.CnaeClasse);
        Assert.Contains(resposta.Avisos, a => a.Contains("LGPD"));
    }

    [Fact]
    public async Task CNPJ_que_a_Receita_nao_conhece_responde_sem_dados()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":null,"uf":null,"regiao":null,"anos":null}""");
        _empresa.ObterAsync("11222333000181", Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseEmpresaResponse>.NaoEncontrado("O CNPJ não foi encontrado no cadastro da Receita Federal."));

        var resposta = await Perguntar("E a empresa 11222333000181?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("não foi encontrado", resposta.Resposta);
    }

    [Fact]
    public async Task Sem_lugar_analisa_o_Brasil_inteiro_e_avisa()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":null,"uf":null,"regiao":null,"anos":null}""");

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem?");

        await _analise.Received(1).ObterAsync("3222",
            Arg.Is<AnaliseQuery>(q => q.Municipio == null && q.Uf == null && q.Regiao == null), Arg.Any<CancellationToken>());
        Assert.Equal("brasil", resposta.Entendimento!.NivelLocal);
        Assert.Contains(resposta.Avisos, a => a.Contains("Brasil inteiro"));
    }

    [Fact]
    public async Task Resposta_traz_as_series_para_os_graficos_da_tela()
    {
        var serie = new SerieDto("Empregos formais", "vínculos", [new PontoSerieDto(2024, 5500), new PontoSerieDto(2025, 5958)]);
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise() with { Series = [serie] }));

        var resposta = await Perguntar();

        Assert.Equal([serie], resposta.Series!);
    }

    [Fact]
    public async Task Resposta_de_negocio_tambem_traz_as_series()
    {
        NegocioConfigurado();
        var serie = new SerieDto("Empregos formais", "vínculos", [new PontoSerieDto(2025, 2000)]);
        _setor.ObterAsync("47211", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor() with { Series = [serie] }));

        var resposta = await Perguntar("Vale a pena abrir uma padaria em Juiz de Fora?");

        Assert.Equal([serie], resposta.Series!);
    }

    [Fact]
    public async Task Teto_diario_de_gasto_atingido_explica_e_indica_as_rotas_sem_IA()
    {
        _modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns<RespostaModelo>(_ => throw new TetoDeGastoAtingidoException(2m));

        var resultado = await Criar().ResponderAsync(new ChatRequest { Pergunta = "Vale a pena ser enfermeiro?" });

        Assert.Equal(StatusServico.Indisponivel, resultado.Status);
        Assert.Contains("limite diário", resultado.Mensagem);
    }

    [Fact]
    public async Task Nome_popular_da_profissao_vem_antes_da_busca_no_catalogo()
    {
        // Caso real: "desenvolvedor" no catálogo CBO só aparece em 3171 (técnicos), a família menor.
        IaExtrai("""{"intencao":"carreira","ocupacoes":["desenvolvedor"],"municipio":null,"uf":null,"regiao":null,"anos":null}""");
        var ti = new Ocupacao("2124", "Analistas de tecnologia da informação");
        _repositorio.ObterOcupacaoAsync("2124", Arg.Any<CancellationToken>()).Returns(ti);
        _repositorio.BuscarOcupacoesAsync("desenvolvedor", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(new Ocupacao("3171", "Técnicos de desenvolvimento de sistemas e aplicações"), "Programador")]);
        _analise.ObterAsync("2124", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));

        var resposta = await Perguntar("De 2020 a 2026 o mercado de desenvolvedor cresceu ou diminuiu no Brasil?");

        await _analise.Received(1).ObterAsync("2124", Arg.Is<AnaliseQuery>(q => q.Desde == 2020 && q.Ate == 2026), Arg.Any<CancellationToken>());
        Assert.Equal("2124", resposta.Entendimento!.CboFamilia);
        Assert.Contains(resposta.Avisos, a => a.Contains("3171"));
    }

    [Fact]
    public async Task Estado_sem_cidade_analisa_o_estado_inteiro()
    {
        // Caso real: "estudar para o setor de desenvolvimento no Piauí" pedia uma cidade.
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Analista de desenvolvimento de sistemas"],"municipio":null,"uf":"PI","regiao":null,"anos":null}""");
        var ti = new Ocupacao("2124", "Analistas de tecnologia da informação");
        _repositorio.BuscarOcupacoesAsync("Analista de desenvolvimento de sistemas", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(ti, "Analista de desenvolvimento de sistemas")]);
        _analise.ObterAsync("2124", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise() with { Local = new LocalDto("estado", "22", "PI") }));

        var resposta = await Perguntar("Vale a pena estudar para o setor de desenvolvimento no Piauí?");

        await _analise.Received(1).ObterAsync("2124", Arg.Is<AnaliseQuery>(q => q.Uf == "PI" && q.Municipio == null), Arg.Any<CancellationToken>());
        Assert.True(resposta.DadosSuficientes);
        Assert.Equal("estado", resposta.Entendimento!.NivelLocal);
        Assert.Equal("PI", resposta.Entendimento.Local);
    }

    [Fact]
    public async Task Estado_escrito_na_pergunta_vale_mesmo_se_a_IA_esquecer()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":null,"uf":null,"regiao":null,"anos":null}""");

        await Perguntar("Vale a pena ser técnico de enfermagem em Minas Gerais?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Uf == "MG"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Estado_chutado_pela_IA_sem_cidade_e_sem_estar_na_pergunta_e_ignorado()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":null,"uf":"SP","regiao":null,"anos":null}""");

        await Perguntar("Vale a pena ser técnico de enfermagem?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Uf == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Nome_de_estado_no_campo_de_cidade_vira_o_estado()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Piauí","uf":null,"regiao":null,"anos":null}""");

        await Perguntar("Vale a pena ser técnico de enfermagem no Piauí?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Uf == "PI" && q.Municipio == null), Arg.Any<CancellationToken>());
        await _repositorio.DidNotReceive().BuscarMunicipiosAsync("Piauí", Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Estado_de_Sao_Paulo_nao_e_a_cidade()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"São Paulo","uf":"SP","regiao":null,"anos":null}""");

        await Perguntar("Vale a pena ser técnico de enfermagem no estado de São Paulo?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Uf == "SP" && q.Municipio == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Regiao_citada_analisa_a_regiao()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":null,"uf":null,"regiao":"nordeste","anos":null}""");

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem no Nordeste?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Regiao == "2"), Arg.Any<CancellationToken>());
        Assert.Equal("regiao", resposta.Entendimento!.NivelLocal);
    }

    [Fact]
    public async Task Sem_profissao_pede_a_profissao()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":[],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");

        var resposta = await Perguntar("Vale a pena trabalhar em Juiz de Fora?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("profissão", resposta.Resposta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cidade_com_mesmo_nome_em_varios_estados_pede_para_escolher()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Bom Jesus","uf":null,"anos":null}""");
        _repositorio.BuscarMunicipiosAsync("Bom Jesus", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            new Municipio("2201903", "Bom Jesus", "PI"),
            new Municipio("4302402", "Bom Jesus", "RS"),
            new Municipio("2501906", "Bom Jesus da Lapa", "BA"),
        ]);

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem em Bom Jesus?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("Bom Jesus (PI)", resposta.Sugestao!.DadosDisponiveis);
        Assert.Contains("Bom Jesus (RS)", resposta.Sugestao.DadosDisponiveis);
        Assert.DoesNotContain("Bom Jesus da Lapa (BA)", resposta.Sugestao.DadosDisponiveis);
    }

    [Fact]
    public async Task UF_informada_escolhe_a_cidade_certa()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Bom Jesus","uf":"RS","anos":null}""");
        _repositorio.BuscarMunicipiosAsync("Bom Jesus", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
            [new Municipio("2201903", "Bom Jesus", "PI"), new Municipio("4302402", "Bom Jesus", "RS")]);
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));

        await Perguntar("Vale a pena ser técnico de enfermagem em Bom Jesus (RS)?");

        await _analise.Received(1).ObterAsync("3222",
            Arg.Is<AnaliseQuery>(q => q.Municipio == "4302402"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Estado_chutado_pela_IA_que_nao_bate_com_a_cidade_e_ignorado()
    {
        // Caso real: "Serra do Salitre" (MG) veio com uf = "DF", que a pessoa não escreveu.
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Serra do Salitre","uf":"DF","anos":null}""");
        var serra = new Municipio("3166808", "Serra do Salitre", "MG");
        _repositorio.BuscarMunicipiosAsync("Serra do Salitre", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([serra]);
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem em Serra do Salitre?");

        Assert.Equal("3166808", resposta.Entendimento!.CodigoMunicipio);
    }

    [Fact]
    public async Task Estado_escrito_pela_pessoa_e_respeitado_mesmo_sem_cidade_nele()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Serra do Salitre","uf":"SP","anos":null}""");
        _repositorio.BuscarMunicipiosAsync("Serra do Salitre", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new Municipio("3166808", "Serra do Salitre", "MG")]);

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem em Serra do Salitre SP?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("(SP)", resposta.Resposta);
    }

    [Fact]
    public async Task Cidade_nao_encontrada_diz_qual_nome_procurou()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Gotham","uf":null,"anos":null}""");

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem em Gotham?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("Gotham", resposta.Resposta);
    }

    [Fact]
    public async Task Tenta_os_nomes_alternativos_da_profissao_ate_achar()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Caixeiro","Operador de caixa"],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");
        var caixa = new Ocupacao("4211", "Caixas e bilheteiros (exceto caixa de banco)");
        _repositorio.BuscarOcupacoesAsync("Operador de caixa", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(caixa, "Operador de caixa")]);
        _analise.ObterAsync("4211", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));

        var resposta = await Perguntar("vale a pena ser caixeiro em JF?");

        Assert.Equal("4211", resposta.Entendimento!.CboFamilia);
    }

    [Fact]
    public async Task Profissao_escrita_na_pergunta_tem_prioridade_sobre_a_ordem_da_IA()
    {
        // Caso real: a IA devolveu ["Enfermeiro", "Técnico de Enfermagem"] e a análise saiu para enfermeiros.
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Enfermeiro","Técnico de Enfermagem"],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");
        _repositorio.BuscarOcupacoesAsync("Enfermeiro", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(new Ocupacao("2235", "Enfermeiros e afins"), "Enfermeiro")]);
        _repositorio.BuscarOcupacoesAsync("Técnico de Enfermagem", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(Enfermagem, "Técnico de enfermagem")]);

        var resposta = await Perguntar("Vale a pena ser técnico de enfermagem em Juiz de Fora?");

        Assert.Equal("3222", resposta.Entendimento!.CboFamilia);
    }

    [Fact]
    public async Task Se_os_nomes_da_IA_nao_existem_procura_as_palavras_da_pergunta()
    {
        // Caso real: para "telemarketing" a IA devolveu um nome que não existe na CBO.
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Vendedor(a) de serviços telefônicos"],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");
        var telemarketing = new Ocupacao("4223", "Operadores de telemarketing e afins");
        _repositorio.BuscarOcupacoesAsync("telemarketing", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new OcupacaoEncontrada(telemarketing, "Operador de telemarketing ativo")]);
        _analise.ObterAsync("4223", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise()));

        var resposta = await Perguntar("Compensa trabalhar com telemarketing em Juiz de Fora?");

        Assert.Equal("4223", resposta.Entendimento!.CboFamilia);
        // palavras comuns e o nome da cidade não viram busca de profissão
        await _repositorio.DidNotReceive().BuscarOcupacoesAsync("trabalhar", Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _repositorio.DidNotReceive().BuscarOcupacoesAsync("juiz", Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confianca_baixa_ganha_aviso_colado_pelo_codigo()
    {
        var baixa = Analise() with { Veredito = Analise().Veredito! with { Confianca = "baixa" } };
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(baixa));

        var resposta = await Perguntar();

        Assert.StartsWith(TextoBom, resposta.Resposta);
        Assert.Contains("confiança desta análise é baixa", resposta.Resposta);
    }

    [Fact]
    public async Task Profissao_nao_encontrada_mostra_os_nomes_tentados()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Influenciador digital"],"municipio":"Juiz de Fora","uf":"MG","anos":null}""");

        var resposta = await Perguntar("Vale a pena ser influencer em JF?");

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("Influenciador digital", resposta.Resposta);
    }

    [Fact]
    public async Task Analise_sem_dados_repassa_a_sugestao_sem_chamar_a_IA_de_novo()
    {
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise(comDados: false)));

        var resposta = await Perguntar();

        Assert.False(resposta.DadosSuficientes);
        Assert.Contains("Sem vínculos formais.", resposta.Resposta);
        await _modelo.Received(1).GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fonte_de_dados_fora_do_ar_vira_indisponivel()
    {
        _analise.ObterAsync("3222", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Indisponivel("DataViva fora do ar"));

        var resultado = await Criar().ResponderAsync(new ChatRequest { Pergunta = "Vale a pena ser técnico de enfermagem em JF?" });

        Assert.Equal(StatusServico.Indisponivel, resultado.Status);
    }

    // ---- Conversa com contexto (front-end em React) ----

    private static readonly Municipio Teresina = new("2211001", "Teresina", "PI");

    private static ContextoConversa ContextoEnfermagemJf => new()
    {
        Intencao = "carreira", Ocupacao = Enfermagem.Nome, CboFamilia = "3222",
        Local = "Juiz de Fora (MG)", NivelLocal = "municipio", CodigoLocal = "3136702",
    };

    private async Task<ChatResponse> Continuar(string pergunta, ContextoConversa contexto)
    {
        var resultado = await Criar().ResponderAsync(new ChatRequest { Pergunta = pergunta, Contexto = contexto });
        Assert.Equal(StatusServico.Ok, resultado.Status);
        return resultado.Valor!;
    }

    [Fact]
    public async Task Continuacao_so_com_o_lugar_usa_a_profissao_da_conversa()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":[],"municipio":"Teresina","uf":null,"regiao":null,"anos":null}""");
        _repositorio.ObterOcupacaoAsync("3222", Arg.Any<CancellationToken>()).Returns(Enfermagem);
        _repositorio.BuscarMunicipiosAsync("Teresina", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([Teresina]);

        await Continuar("E em Teresina?", ContextoEnfermagemJf);

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Municipio == "2211001"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Continuacao_so_com_a_profissao_usa_o_lugar_da_conversa()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":null,"uf":null,"regiao":null,"anos":null}""");
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);

        var resposta = await Continuar("E técnico de enfermagem?", ContextoEnfermagemJf with { CboFamilia = "2235", Ocupacao = "Enfermeiros" });

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Municipio == "3136702"), Arg.Any<CancellationToken>());
        Assert.DoesNotContain(resposta.Avisos, a => a.Contains("Brasil inteiro"));
    }

    [Fact]
    public async Task Brasil_dito_na_pergunta_vale_mais_que_a_cidade_copiada_do_contexto()
    {
        // A IA recebe o contexto e às vezes copia a cidade dele, mesmo quando a pessoa pediu o Brasil.
        IaExtrai("""{"intencao":"carreira","ocupacoes":[],"municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        _repositorio.ObterOcupacaoAsync("3222", Arg.Any<CancellationToken>()).Returns(Enfermagem);

        await Continuar("E no Brasil todo?", ContextoEnfermagemJf);

        await _analise.Received(1).ObterAsync("3222",
            Arg.Is<AnaliseQuery>(q => q.Municipio == null && q.Uf == null && q.Regiao == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_IA_recebe_o_contexto_da_conversa_para_entender_a_continuacao()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":[],"municipio":"Teresina","uf":null,"regiao":null,"anos":null}""");
        _repositorio.ObterOcupacaoAsync("3222", Arg.Any<CancellationToken>()).Returns(Enfermagem);
        _repositorio.BuscarMunicipiosAsync("Teresina", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([Teresina]);

        await Continuar("E em Teresina?", ContextoEnfermagemJf);

        await _modelo.Received().GerarAsync(Arg.Is<PedidoModelo>(p => p.Esquema.HasValue
            && p.Mensagens[0].Texto.Contains("Técnicos e auxiliares de enfermagem")
            && p.Mensagens[0].Texto.Contains("Juiz de Fora (MG)")
            && p.Mensagens[0].Texto.Contains("E em Teresina?")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Continuacao_de_negocio_usa_o_setor_da_conversa()
    {
        NegocioConfigurado();
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Teresina","uf":null,"regiao":null,"anos":null}""");
        _repositorio.ObterSetorAsync("47211", Arg.Any<CancellationToken>()).Returns(Padaria);
        _repositorio.BuscarMunicipiosAsync("Teresina", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([Teresina]);
        _setor.ObterAsync("47211", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor()));
        var contexto = new ContextoConversa
        {
            Intencao = "negocio", Setor = Padaria.Nome, CnaeClasse = "47211",
            Local = "Juiz de Fora (MG)", NivelLocal = "municipio", CodigoLocal = "3136702",
        };

        await Continuar("E em Teresina?", contexto);

        await _setor.Received(1).ObterAsync("47211", Arg.Is<AnaliseQuery>(q => q.Municipio == "2211001"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Trocar_de_profissao_para_negocio_no_mesmo_lugar()
    {
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":"farmácia","municipio":null,"uf":null,"regiao":null,"anos":null}""");
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);
        _repositorio.BuscarSetoresAsync("farmácia", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new SetorEncontrado(new Setor("47717", "Comércio varejista de produtos farmacêuticos", "G"), "Farmácia")]);
        _setor.ObterAsync("47717", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(AnaliseSetor()));
        IaRedige(TextoNegocio);

        await Continuar("E se eu abrir uma farmácia aqui?", ContextoEnfermagemJf);

        await _setor.Received(1).ObterAsync("47717", Arg.Is<AnaliseQuery>(q => q.Municipio == "3136702"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Entendimento_traz_o_codigo_do_lugar_para_o_proximo_contexto()
    {
        var resposta = await Perguntar();

        Assert.Equal("3136702", resposta.Entendimento!.CodigoLocal);
    }

    // ---- Assunto da conversa e comparação entre lugares ----

    private static readonly Municipio Picos = new("2208007", "Picos", "PI");
    private static readonly Setor Software = new("62015", "Desenvolvimento de programas de computador sob encomenda", "J");

    private static ContextoConversa ContextoSoftwarePicos => new()
    {
        Intencao = "negocio", Setor = Software.Nome, CnaeClasse = "62015",
        Local = "Picos (PI)", NivelLocal = "municipio", CodigoLocal = "2208007",
    };

    private static AnaliseSetorResponse SetorEm(Municipio m, string nivel, int pontos, string motivo) => AnaliseSetor() with
    {
        Setor = new SetorDto("62015", Software.Nome, "J"),
        Local = new LocalDto("municipio", m.CodigoIbge, m.NomeCompleto),
        Veredito = new VereditoDto(nivel, nivel == "verde" ? "Boa aposta" : "Depende", pontos, "media", [motivo]),
    };

    private void SoftwareEmPicosETeresina(int pontosPicos = 1, int pontosTeresina = 3)
    {
        _repositorio.ObterSetorAsync("62015", Arg.Any<CancellationToken>()).Returns(Software);
        _repositorio.ObterMunicipioAsync("2208007", Arg.Any<CancellationToken>()).Returns(Picos);
        _repositorio.ObterMunicipioAsync("2211001", Arg.Any<CancellationToken>()).Returns(Teresina);
        _repositorio.BuscarMunicipiosAsync("Picos", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([Picos]);
        _repositorio.BuscarMunicipiosAsync("Teresina", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([Teresina]);
        _setor.ObterAsync("62015", Arg.Is<AnaliseQuery>(q => q.Municipio == "2208007"), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(SetorEm(Picos, "amarelo", pontosPicos, "Empregos crescendo 12,8% ao ano em PI.")));
        _setor.ObterAsync("62015", Arg.Is<AnaliseQuery>(q => q.Municipio == "2211001"), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseSetorResponse>.Ok(SetorEm(Teresina, pontosTeresina >= 2 ? "verde" : "amarelo", pontosTeresina, "Empregos crescendo 11,7% ao ano em Teresina (PI).")));
    }

    [Fact]
    public async Task Profissao_que_a_IA_inventou_fora_da_pergunta_nao_troca_o_assunto_da_conversa()
    {
        // Caso real: na conversa sobre o negócio de software em Picos, "compare … nessa área" virou
        // a profissão analista de TI (CBO 2124), que não estava na pergunta.
        SoftwareEmPicosETeresina();
        IaExtrai("""{"intencao":"carreira","ocupacoes":["desenvolvedor"],"setor":null,"municipio":"Picos","uf":"PI","regiao":null,"anos":null}""");
        IaRedige("Teresina parece melhor que Picos. Empregos crescendo 11,7% ao ano em Teresina, contra 12,8% no PI.");

        await Continuar("Como está o mercado em Picos nessa área?", ContextoSoftwarePicos);

        await _setor.Received(1).ObterAsync("62015", Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
        await _analise.DidNotReceive().ObterAsync(Arg.Any<string>(), Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Compara_dois_lugares_citados_na_pergunta_com_o_assunto_da_conversa()
    {
        SoftwareEmPicosETeresina(pontosPicos: 1, pontosTeresina: 3);
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Picos","uf":"PI","regiao":null,"comparar_com":"Teresina","anos":null}""");
        IaRedige("Teresina parece melhor que Picos. Empregos crescendo 11,7% ao ano em Teresina, contra 12,8% no PI.");

        var resposta = await Continuar("Compare o mercado de Picos e Teresina e qual está valendo mais a pena nessa área", ContextoSoftwarePicos);

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal(["Picos (PI)", "Teresina (PI)"], resposta.Comparacao!.Select(c => c.Local.Nome));
        Assert.Equal([1, 3], resposta.Comparacao!.Select(c => c.Veredito!.Pontos));
        Assert.StartsWith("Teresina parece melhor que Picos", resposta.Resposta);
        Assert.Equal("62015", resposta.Entendimento!.CnaeClasse);
    }

    [Fact]
    public async Task Comparacao_pelos_botoes_usa_o_lugar_da_conversa_e_o_lugar_escolhido()
    {
        SoftwareEmPicosETeresina();
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Teresina","uf":"PI","regiao":null,"anos":null}""");
        IaRedige("Teresina parece melhor que Picos. Empregos crescendo 11,7% ao ano em Teresina, contra 12,8% no PI.");

        var resultado = await Criar().ResponderAsync(new ChatRequest
        {
            Pergunta = "Compare Picos (PI) com Teresina (PI)",
            Contexto = ContextoSoftwarePicos,
            CompararCom = new LugarConversa { Local = "Teresina (PI)", NivelLocal = "municipio", CodigoLocal = "2211001" },
        });

        Assert.Equal(["Picos (PI)", "Teresina (PI)"], resultado.Valor!.Comparacao!.Select(c => c.Local.Nome));
    }

    [Fact]
    public async Task Conclusao_da_comparacao_e_do_codigo_e_a_IA_que_contradiz_e_descartada()
    {
        SoftwareEmPicosETeresina(pontosPicos: 1, pontosTeresina: 3);
        IaExtrai("""{"intencao":"negocio","ocupacoes":[],"setor":null,"municipio":"Picos","uf":"PI","regiao":null,"comparar_com":"Teresina","anos":null}""");
        IaRedige("Picos parece melhor. Empregos crescendo 12,8% ao ano no PI, contra 11,7% em Teresina.");

        var resposta = await Continuar("Compare Picos e Teresina", ContextoSoftwarePicos);

        Assert.False(resposta.TextoGeradoPorIa);
        Assert.StartsWith("Teresina (PI) parece melhor que Picos (PI)", resposta.Resposta);
    }

    [Fact]
    public async Task Comparacao_de_profissao_entre_cidade_e_Brasil()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        IaRedige("Juiz de Fora (MG) e Brasil estão parecidos. Empregos crescendo 4,9% ao ano em Juiz de Fora.");
        _analise.ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Municipio == null), Arg.Any<CancellationToken>())
            .Returns(ResultadoServico<AnaliseCarreiraResponse>.Ok(Analise() with { Local = new LocalDto("brasil", "", "Brasil") }));

        var resultado = await Criar().ResponderAsync(new ChatRequest
        {
            Pergunta = "Compare técnico de enfermagem em Juiz de Fora com o Brasil",
            CompararCom = new LugarConversa { Local = "Brasil", NivelLocal = "brasil", CodigoLocal = "" },
        });

        Assert.Equal(["Juiz de Fora (MG)", "Brasil"], resultado.Valor!.Comparacao!.Select(c => c.Local.Nome));
    }

    // Caso real: "…no Brasil?" virou Brasília (DF). A IA pôs "Brasil" no campo da cidade, e a busca
    // de municípios acha "Brasília" porque o nome contém "brasil".
    [Theory]
    [InlineData("Brasil")]
    [InlineData("Brasília")]
    public async Task Brasil_na_pergunta_e_o_pais_e_nao_Brasilia(string cidadeDaIa)
    {
        IaExtrai($$"""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"{{cidadeDaIa}}","uf":"DF","regiao":null,"anos":null}""");
        _repositorio.BuscarMunicipiosAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new Municipio("5300108", "Brasília", "DF")]);

        await Perguntar("Como está o mercado de técnico de enfermagem no Brasil?");

        await _analise.Received(1).ObterAsync("3222",
            Arg.Is<AnaliseQuery>(q => q.Municipio == null && q.Uf == null && q.Regiao == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Brasilia_escrita_na_pergunta_continua_sendo_Brasilia()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Brasília","uf":"DF","regiao":null,"anos":null}""");
        _repositorio.BuscarMunicipiosAsync("Brasília", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new Municipio("5300108", "Brasília", "DF")]);

        await Perguntar("Vale a pena ser técnico de enfermagem em Brasília?");

        await _analise.Received(1).ObterAsync("3222", Arg.Is<AnaliseQuery>(q => q.Municipio == "5300108"), Arg.Any<CancellationToken>());
    }

    // Caso real (revisão externa): "Quais cidades do Nordeste oferecem mais oportunidades… em TI?"
    // foi respondida com o Nordeste inteiro, sem dizer que a pergunta era sobre cidades.
    [Fact]
    public async Task Pergunta_sobre_quais_cidades_devolve_o_ranking_de_contratacoes()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["analista de TI"],"municipio":null,"uf":null,"regiao":"nordeste","anos":null}""");
        var ti = new Ocupacao("2124", "Analistas de tecnologia da informação");
        _repositorio.ObterOcupacaoAsync("2124", Arg.Any<CancellationToken>()).Returns(ti);
        _momento.RankingCidadesOcupacaoAsync("2124", Arg.Is<Localidade>(l => l.Codigo == "2"), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<RankingCidades>.Sucesso(new RankingCidades("out/2025 a set/2026",
                [new CidadeNoRanking("2611606", "Recife (PE)", 2100, 1900), new CidadeNoRanking("2304400", "Fortaleza (CE)", 1800, 1850)]),
                "Novo CAGED (Ministério do Trabalho)", DateTimeOffset.UnixEpoch));

        var resposta = await Perguntar("Quais cidades do Nordeste oferecem mais oportunidades de emprego formal na área de TI?");

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal(["Recife (PE)", "Fortaleza (CE)"], resposta.Ranking!.Select(c => c.Municipio));
        Assert.Equal(-50, resposta.Ranking![1].Saldo);
        Assert.StartsWith("Nos últimos 12 meses (out/2025 a set/2026), as cidades do Nordeste que mais contrataram", resposta.Resposta);
        Assert.Contains("Recife (PE), com 2.100 contratações", resposta.Resposta);
        Assert.Equal("2124", resposta.Entendimento!.CboFamilia);
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("CAGED"));
        await _analise.DidNotReceive().ObterAsync(Arg.Any<string>(), Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ranking_pedido_numa_cidade_usa_o_estado_dela()
    {
        IaExtrai("""{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":null}""");
        _momento.RankingCidadesOcupacaoAsync("3222", Arg.Any<Localidade>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<RankingCidades>.Sucesso(new RankingCidades("out/2025 a set/2026",
                [new CidadeNoRanking("3106200", "Belo Horizonte (MG)", 5000, 4000)]), "Novo CAGED", DateTimeOffset.UnixEpoch));

        await Perguntar("Quais cidades perto de Juiz de Fora mais contratam técnico de enfermagem?");

        await _momento.Received(1).RankingCidadesOcupacaoAsync("3222", Arg.Is<Localidade>(l => l.Codigo == "31"), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }
}
