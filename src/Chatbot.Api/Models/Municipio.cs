namespace Chatbot.Api.Models;

/// <summary>Município brasileiro identificado pelo código IBGE de 7 dígitos.</summary>
public sealed record Municipio
{
    public string CodigoIbge { get; }
    public string Nome { get; }
    public string Uf { get; }

    public Municipio(string codigoIbge, string nome, string uf)
    {
        if (!CodigoValido(codigoIbge))
            throw new ArgumentException("O código IBGE do município deve ter 7 dígitos.", nameof(codigoIbge));

        CodigoIbge = codigoIbge;
        Nome = nome;
        Uf = uf;
    }

    /// <summary>O DataViva usa o código IBGE sem o dígito verificador (6 dígitos).</summary>
    public string CodigoDataViva => CodigoIbge[..6];

    public string NomeCompleto => $"{Nome} ({Uf})";

    /// <summary>Os 2 primeiros dígitos do código IBGE identificam a UF (31 = MG).</summary>
    public string CodigoUf => CodigoIbge[..2];

    public Localidade Estado => Localidade.DoEstado(CodigoUf, Uf);

    public static implicit operator Localidade(Municipio m) => Localidade.DoMunicipio(m);

    public static bool CodigoValido(string? codigo) =>
        codigo is { Length: 7 } && codigo.All(char.IsAsciiDigit);
}
