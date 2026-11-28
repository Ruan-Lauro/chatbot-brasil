using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Services;

/// <summary>Caso de uso "Como está o mercado desta empresa (CNPJ)?".</summary>
public interface IAnaliseEmpresaService
{
    Task<ResultadoServico<AnaliseEmpresaResponse>> ObterAsync(string cnpj, CancellationToken ct = default);
}

/// <summary>
/// Busca o cadastro público do CNPJ e analisa o mercado do setor dele (CNAE principal) na cidade
/// onde a empresa está. Não avalia a empresa em si: não é recomendação de investimento.
/// </summary>
public sealed class AnaliseEmpresaService(
    IFonteEmpresas fonteEmpresas,
    IRepositorioReferencia repositorio,
    IAnaliseSetorService analiseSetor) : IAnaliseEmpresaService
{
    public const string AvisoEmpresa =
        "A análise é do mercado do setor na cidade da empresa, não da empresa: não diz se ela vai bem " +
        "nem se vale investir nela. Os sócios não são exibidos (LGPD).";

    public async Task<ResultadoServico<AnaliseEmpresaResponse>> ObterAsync(string cnpj, CancellationToken ct = default)
    {
        var digitos = Cnpj.Normalizar(cnpj);
        if (digitos is null)
            return ResultadoServico<AnaliseEmpresaResponse>.NaoEncontrado($"O CNPJ {cnpj} é inválido (dígitos verificadores não conferem).");

        var resultado = await fonteEmpresas.ObterEmpresaAsync(digitos, ct);
        if (resultado.Status == StatusDado.Erro)
            return ResultadoServico<AnaliseEmpresaResponse>.Indisponivel(resultado.Motivo!);
        if (!resultado.TemDados)
            return ResultadoServico<AnaliseEmpresaResponse>.NaoEncontrado(resultado.Motivo!);

        var empresa = resultado.Dados!;
        var mercado = await analiseSetor.ObterAsync(empresa.CnaeClasse, await ConsultaAsync(empresa, ct), ct);
        if (mercado.Status != StatusServico.Ok)
            return new ResultadoServico<AnaliseEmpresaResponse>(mercado.Status, null, mercado.Mensagem);

        var avisos = new List<string> { AvisoEmpresa };
        if (!empresa.Ativa)
            avisos.Add($"Atenção: no cadastro da Receita, a situação deste CNPJ é {empresa.Situacao}.");

        // Caso real (Magazine Luiza, sede em Franca): numa empresa grande, boa parte dos empregos do
        // setor na cidade da sede é dela mesma, e a tendência da cidade reflete mais a empresa que o
        // mercado. O setor no Brasil inteiro entra para comparar.
        AnaliseSetorResponse? mercadoBrasil = null;
        if (empresa.GrandePorte && mercado.Valor!.Local.Nivel != "brasil")
        {
            var brasil = await analiseSetor.ObterAsync(empresa.CnaeClasse, new AnaliseQuery(), ct);
            if (brasil.Status == StatusServico.Ok) mercadoBrasil = brasil.Valor;
            avisos.Add($"Empresa de grande porte: em {mercado.Valor.Local.Nome}, onde fica este CNPJ, boa parte dos " +
                       "empregos do setor pode ser da própria empresa (sede, escritórios, centros de distribuição), e " +
                       "ela atua em outros lugares. Por isso a análise mostra também o setor no Brasil inteiro.");
        }

        return ResultadoServico<AnaliseEmpresaResponse>.Ok(
            new AnaliseEmpresaResponse(empresa.ParaDto(), mercado.Valor!, avisos, mercadoBrasil));
    }

    /// <summary>A cidade da empresa; se ela não estiver no catálogo (ou vier sem código), o estado.</summary>
    private async Task<AnaliseQuery> ConsultaAsync(Empresa empresa, CancellationToken ct)
    {
        if (empresa.CodigoMunicipioIbge is { } codigo && await repositorio.ObterMunicipioAsync(codigo, ct) is not null)
            return new AnaliseQuery { Municipio = codigo };

        return Geografia.Estado(empresa.Uf) is { } estado ? new AnaliseQuery { Uf = estado.Sigla } : new AnaliseQuery();
    }
}
