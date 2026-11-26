using System.Net;
using System.Text;

namespace Chatbot.Tests.Apoio;

/// <summary>
/// Substitui a internet nos testes: devolve respostas pré-definidas e
/// guarda as URLs pedidas para conferência.
/// </summary>
public sealed class HttpFalso : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    public List<string> UrlsChamadas { get; } = [];
    public List<string> CorposEnviados { get; } = [];

    private HttpFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    public static HttpFalso ComArquivo(string arquivoFixture) =>
        new(_ => Resposta(HttpStatusCode.OK, Fixtures.Ler(arquivoFixture)));

    public static HttpFalso ComStatus(HttpStatusCode status) =>
        new(_ => Resposta(status, "{\"erro\":\"falha simulada\"}"));

    public static HttpFalso ComExcecao(Exception excecao) => new(_ => throw excecao);

    public static HttpFalso ComConteudo(string conteudo) =>
        new(_ => Resposta(HttpStatusCode.OK, conteudo));

    /// <summary>Escolhe o arquivo pelo primeiro trecho de URL que casar; sem rota → 404.</summary>
    public static HttpFalso ComRotas(params (string trechoUrl, string arquivo)[] rotas) =>
        new(req =>
        {
            var url = Uri.UnescapeDataString(req.RequestUri!.ToString());
            foreach (var (trecho, arquivo) in rotas)
                if (url.Contains(trecho)) return Resposta(HttpStatusCode.OK, Fixtures.Ler(arquivo));
            return Resposta(HttpStatusCode.NotFound, "{}");
        });

    public HttpClient CriarCliente(string urlBase) => new(this) { BaseAddress = new Uri(urlBase) };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        UrlsChamadas.Add(Uri.UnescapeDataString(request.RequestUri!.ToString()));
        if (request.Content is not null)
            CorposEnviados.Add(request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
        return Task.FromResult(_responder(request));
    }

    private static HttpResponseMessage Resposta(HttpStatusCode status, string conteudo) =>
        new(status) { Content = new StringContent(conteudo, Encoding.UTF8, "application/json") };
}

public static class Fixtures
{
    public static string Ler(string arquivo) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", arquivo), Encoding.UTF8);
}

/// <summary>Relógio parado, para testar datas sem depender da hora real.</summary>
public sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = agora;
    public override DateTimeOffset GetUtcNow() => Agora;

    public static RelogioFixo Padrao() => new(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero));
}
