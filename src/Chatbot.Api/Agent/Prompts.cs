using System.Collections.Concurrent;
using System.Reflection;

namespace Chatbot.Api.Agent;

/// <summary>
/// Prompts ficam em arquivos .md dentro de <c>Agent/Prompts</c>, embutidos no executável.
/// Assim o texto é versionado no Git e revisado como qualquer outro arquivo.
/// </summary>
public static class Prompts
{
    private static readonly ConcurrentDictionary<string, string> Lidos = new();

    public static string Ler(string nome) => Lidos.GetOrAdd(nome, n =>
    {
        var assembly = Assembly.GetExecutingAssembly();
        var recurso = assembly.GetManifestResourceNames()
            .SingleOrDefault(r => r.EndsWith($".Agent.Prompts.{n}.md", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Prompt '{n}' não encontrado em Agent/Prompts.");

        using var leitor = new StreamReader(assembly.GetManifestResourceStream(recurso)!);
        return leitor.ReadToEnd().Trim();
    });
}
