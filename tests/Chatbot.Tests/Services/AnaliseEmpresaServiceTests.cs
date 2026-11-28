using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using NSubstitute;

namespace Chatbot.Tests.Services;

public class AnaliseEmpresaServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    private readonly IFonteEmpresas _empresas = Substitute.For<IFonteEmpresas>();
    private readonly IRepositorioReferencia _repositorio = Substitute.For<IRepositorioReferencia>();
    private readonly IAnaliseSetorService _setor = Substitute.For<IAnaliseSetorService>();

    public AnaliseEmpresaServiceTests()
    {
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);
        _setor.ObterAsync(Arg.Any<string>(), Arg.Any<AnaliseQuery>(), Arg.Any<CancellationToken>()).Returns(ci =>
            ResultadoServico<AnaliseSetorResponse>.Ok(new AnaliseSetorResponse(
                new SetorDto(ci.ArgAt<string>(0), "Padaria", "G"), new LocalDto("municipio", "3136702", "Juiz de Fora (MG)"),
                true, null, [], [], [], ["aviso do setor"], null)));
    }

    private static Empresa Padaria(string situacao = "ATIVA", string? municipio = "3136702") => new(
        "11222333000181", "PADARIA EXEMPLO LTDA", "PAO BOM", situacao, "4721102",
        "Padaria e confeitaria com predominância de revenda", municipio, "JUIZ DE FORA", "MG", "MICRO EMPRESA",
        new DateOnly(2015, 3, 10), Matriz: true);

    private void Responde(Empresa empresa) =>
        _empresas.ObterEmpresaAsync(empresa.Cnpj, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<Empresa>.Sucesso(empresa, "Receita", Agora));

    private AnaliseEmpresaService Criar() => new(_empresas, _repositorio, _setor);

    [Fact]
    public async Task Analisa_o_mercado_do_setor_da_empresa_na_cidade_dela()
    {
        Responde(Padaria());

        var resposta = (await Criar().ObterAsync("11.222.333/0001-81")).Valor!;

        Assert.Equal("11.222.333/0001-81", resposta.Empresa.Cnpj);
        Assert.Equal("4721102", resposta.Empresa.CnaeSubclasse);
        Assert.Equal("47211", resposta.Mercado.Setor.CnaeClasse);
        await _setor.Received(1).ObterAsync("47211", Arg.Is<AnaliseQuery>(q => q.Municipio == "3136702"), Arg.Any<CancellationToken>());
        Assert.Contains(resposta.Avisos, a => a.Contains("mercado do setor"));
    }

    [Fact]
    public async Task Empresa_baixada_ganha_aviso()
    {
        Responde(Padaria(situacao: "BAIXADA"));

        var resposta = (await Criar().ObterAsync("11222333000181")).Valor!;

        Assert.Contains(resposta.Avisos, a => a.Contains("BAIXADA"));
    }

    [Fact]
    public async Task Municipio_desconhecido_analisa_o_estado()
    {
        Responde(Padaria(municipio: null));

        await Criar().ObterAsync("11222333000181");

        await _setor.Received(1).ObterAsync("47211", Arg.Is<AnaliseQuery>(q => q.Uf == "MG" && q.Municipio == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CNPJ_nao_encontrado_e_404()
    {
        _empresas.ObterEmpresaAsync("11222333000181", Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<Empresa>.SemDado("O CNPJ não foi encontrado.", "Receita", Agora));

        Assert.Equal(StatusServico.NaoEncontrado, (await Criar().ObterAsync("11222333000181")).Status);
    }

    [Fact]
    public async Task Receita_fora_do_ar_e_503()
    {
        _empresas.ObterEmpresaAsync("11222333000181", Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<Empresa>.Erro("Fora do ar.", "Receita", Agora));

        Assert.Equal(StatusServico.Indisponivel, (await Criar().ObterAsync("11222333000181")).Status);
    }

    [Fact]
    public async Task Resposta_nao_tem_socios_nem_contato()
    {
        Responde(Padaria());

        var json = System.Text.Json.JsonSerializer.Serialize((await Criar().ObterAsync("11222333000181")).Valor);

        Assert.DoesNotContain("socio", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("qsa", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("telefone", json, StringComparison.OrdinalIgnoreCase);
    }

    // Caso real: Magazine Luiza (sede em Franca, porte "DEMAIS"). Os empregos do varejo em Franca
    // são em boa parte da própria empresa, e a queda de 7,9% ao ano refletia mais ela que o mercado.
    [Fact]
    public async Task Empresa_de_grande_porte_tambem_analisa_o_setor_no_Brasil_e_avisa()
    {
        Responde(Padaria() with { Porte = "DEMAIS" });

        var resposta = (await Criar().ObterAsync("11222333000181")).Valor!;

        Assert.NotNull(resposta.MercadoBrasil);
        await _setor.Received(1).ObterAsync("47211",
            Arg.Is<AnaliseQuery>(q => q.Municipio == null && q.Uf == null && q.Regiao == null), Arg.Any<CancellationToken>());
        Assert.Contains(resposta.Avisos, a => a.Contains("grande porte") && a.Contains("própria empresa"));
    }

    [Fact]
    public async Task Micro_e_pequena_empresa_ficam_so_na_cidade()
    {
        Responde(Padaria());

        var resposta = (await Criar().ObterAsync("11222333000181")).Valor!;

        Assert.Null(resposta.MercadoBrasil);
        Assert.DoesNotContain(resposta.Avisos, a => a.Contains("grande porte"));
    }
}
