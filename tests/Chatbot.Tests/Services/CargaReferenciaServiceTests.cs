using Chatbot.Api.Data;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Chatbot.Tests.Apoio;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Chatbot.Tests.Services;

public class CargaReferenciaServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
    private readonly IFonteMunicipios _municipios = Substitute.For<IFonteMunicipios>();
    private readonly IFonteOcupacoes _ocupacoes = Substitute.For<IFonteOcupacoes>();
    private readonly RepositorioReferencia _repositorio = new(BancoDeTeste.Criar());

    private CargaReferenciaService Criar() =>
        new(_repositorio, _municipios, _ocupacoes, NullLogger<CargaReferenciaService>.Instance);

    private void FontesRespondem()
    {
        _municipios.ListarMunicipiosAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<IReadOnlyList<Municipio>>.Sucesso([new Municipio("3136702", "Juiz de Fora", "MG")], "IBGE", Agora));
        _ocupacoes.ListarOcupacoesAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<IReadOnlyList<OcupacaoCatalogo>>.Sucesso(
                [new OcupacaoCatalogo("322205", "Técnico de enfermagem", "3222", "Técnicos e auxiliares de enfermagem")],
                "DataViva", Agora));
    }

    [Fact]
    public async Task Banco_vazio_carrega_municipios_e_ocupacoes()
    {
        FontesRespondem();

        await Criar().GarantirCargaAsync();

        Assert.Equal((1, 1), await _repositorio.ContarAsync());
    }

    [Fact]
    public async Task Banco_ja_carregado_nao_chama_as_fontes_de_novo()
    {
        FontesRespondem();
        await Criar().GarantirCargaAsync();

        await Criar().GarantirCargaAsync();

        await _municipios.Received(1).ListarMunicipiosAsync(Arg.Any<CancellationToken>());
        await _ocupacoes.Received(1).ListarOcupacoesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fonte_fora_do_ar_nao_derruba_a_carga_da_outra()
    {
        _municipios.ListarMunicipiosAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<IReadOnlyList<Municipio>>.Erro("fora do ar", "IBGE", Agora));
        _ocupacoes.ListarOcupacoesAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<IReadOnlyList<OcupacaoCatalogo>>.Sucesso(
                [new OcupacaoCatalogo("322205", "Técnico de enfermagem", "3222", "Técnicos e auxiliares de enfermagem")],
                "DataViva", Agora));

        await Criar().GarantirCargaAsync();

        Assert.Equal((0, 1), await _repositorio.ContarAsync());
    }

    [Fact]
    public async Task Carrega_os_setores_CNAE_quando_a_tabela_esta_vazia()
    {
        FontesRespondem();
        var setores = Substitute.For<IFonteSetores>();
        setores.ListarSetoresAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<IReadOnlyList<SetorCatalogo>>.Sucesso(
                [new SetorCatalogo("9602501", "Cabeleireiros", "96025", "Cabeleireiros e outras atividades", "S")], "DataViva", Agora));
        var carga = new CargaReferenciaService(_repositorio, _municipios, _ocupacoes, NullLogger<CargaReferenciaService>.Instance, setores);

        await carga.GarantirCargaAsync();
        await carga.GarantirCargaAsync();

        Assert.Equal(1, await _repositorio.ContarSetoresAsync());
        await setores.Received(1).ListarSetoresAsync(Arg.Any<CancellationToken>());
    }
}
