namespace Chatbot.Api.Models;

/// <summary>
/// De-para família CBO → cursos superiores (código CINE do INEP, como "0913E01" = Enfermagem).
/// Montado à mão para as profissões de nível superior mais procuradas. Um código de 4 dígitos
/// vale para todos os cursos que começam com ele (ex.: "0114" = licenciaturas).
/// </summary>
/// <remarks>
/// Regras do de-para: cada curso entra em uma família só (para não contar os mesmos formados
/// duas vezes) e famílias que dividem um curso com outras (ex.: médicos clínicos e cirurgiões)
/// ficam com o curso só na família principal. Ocupações técnicas não entram: o técnico se forma
/// no ensino médio, que o Censo da Educação Superior não cobre.
/// </remarks>
public static class CursosDaOcupacao
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Todos = new Dictionary<string, IReadOnlyList<string>>
    {
        // Ciências, computação e engenharia
        ["2011"] = ["0512B02"],                                     // Biotecnologia
        ["2021"] = ["0714E05", "0714E09"],                          // Engenharia de controle e automação, mecatrônica
        ["2111"] = ["0541M01", "0541M02"],                          // Matemática
        ["2112"] = ["0542E01", "0542C01"],                          // Estatística, ciências atuariais
        ["2122"] = ["0714E04"],                                     // Engenharia de computação
        ["2124"] = ["0613C01", "0613E01", "0613S01", "0613S02", "0613I01", "0612B01",
                    "0612R01", "0612S01", "0612G01", "0681C01"],    // Computação e TI
        ["2131"] = ["0533F01", "0533F02", "0533F03"],               // Física
        ["2132"] = ["0531Q01", "0531Q02"],                          // Química
        ["2134"] = ["0532G01", "0532G02", "0532O01"],               // Geofísica, geologia, oceanografia
        ["2140"] = ["0712E01", "0712E02"],                          // Engenharia ambiental
        ["2141"] = ["0731A02"],                                     // Arquitetura e urbanismo
        ["2142"] = ["0732E01", "0732E02", "0732E03"],               // Engenharia civil
        ["2143"] = ["0713E05", "0713E04", "0714E08", "0714E07"],    // Engenharia elétrica e eletrônica
        ["2144"] = ["0715E02", "0716E01", "0716E02", "0716E03", "0716E05"], // Engenharia mecânica e afins
        ["2145"] = ["0711E05", "0711E01"],                          // Engenharia química
        ["2146"] = ["0715E03", "0722E01"],                          // Engenharia metalúrgica e de materiais
        ["2147"] = ["0724E01", "0724E02"],                          // Engenharia de minas e de petróleo
        ["2148"] = ["0731E01", "0731E02", "0731E03"],               // Engenharia cartográfica e de agrimensura
        ["2149"] = ["0725E02", "0725E01", "0725E03"],               // Engenharia de produção
        ["2153"] = ["1041C01"],                                     // Ciências aeronáuticas

        // Agrárias e saúde
        ["2211"] = ["0511B01"],                                     // Biologia (bacharelado)
        ["2212"] = ["0914B01"],                                     // Biomedicina
        ["2221"] = ["0811A04", "0811E01", "0821E01", "0831E01"],    // Agronomia, eng. agrícola, florestal e de pesca
        ["2222"] = ["0721E01"],                                     // Engenharia de alimentos
        ["2232"] = ["0911O01"],                                     // Odontologia
        ["2233"] = ["0841M01", "0811Z01"],                          // Medicina veterinária, zootecnia
        ["2234"] = ["0916F01"],                                     // Farmácia
        ["2235"] = ["0913E01"],                                     // Enfermagem
        ["2236"] = ["0915F01"],                                     // Fisioterapia
        ["2237"] = ["0915N01"],                                     // Nutrição
        ["2238"] = ["0915F02"],                                     // Fonoaudiologia
        ["2239"] = ["0915T01"],                                     // Terapia ocupacional
        ["2241"] = ["0915E01", "0114E03"],                          // Educação física (bacharelado e licenciatura)
        ["2251"] = ["0912M01"],                                     // Medicina

        // Educação
        ["2312"] = ["0113P01", "0112E01"],                          // Pedagogia, educação infantil
        ["2321"] = ["0114", "0115"],                                // Licenciaturas (formação de professor)
        ["2392"] = ["0113E02"],                                     // Educação especial

        // Direito, negócios e sociais
        ["2410"] = ["0421D01"],                                     // Direito
        ["2511"] = ["0312A01", "0312C02", "0312S01"],               // Antropologia, ciências sociais, sociologia
        ["2512"] = ["0311E01"],                                     // Economia
        ["2513"] = ["0312G01"],                                     // Geografia (bacharelado)
        ["2515"] = ["0313P01"],                                     // Psicologia
        ["2516"] = ["0923S01"],                                     // Serviço social
        ["2521"] = ["0413A01", "0413A02"],                          // Administração
        ["2522"] = ["0411C01"],                                     // Contabilidade
        ["2523"] = ["0415S01"],                                     // Secretariado
        ["2524"] = ["0413G07"],                                     // Gestão de pessoas
        ["2527"] = ["0413L01"],                                     // Logística
        ["2531"] = ["0414P01", "0414M01"],                          // Publicidade e propaganda, marketing
        ["2611"] = ["0321J01"],                                     // Jornalismo
        ["2612"] = ["0322B01"],                                     // Biblioteconomia
        ["2613"] = ["0322A01", "0322M01"],                          // Arquivologia, museologia
        ["2614"] = ["0231L22"],                                     // Tradutor e intérprete
        ["2618"] = ["0211F01"],                                     // Fotografia
        ["2629"] = ["0212D03"],                                     // Design de interiores
        ["2711"] = ["1013G01"],                                     // Gastronomia
    };

    /// <summary>Cursos que pertencem a outra família, mesmo cabendo no prefixo (ex.: licenciatura em Educação física).</summary>
    private static readonly Dictionary<string, string[]> Excecoes = new()
    {
        ["2321"] = ["0114E03", "0114E05"],
    };

    /// <summary>
    /// Códigos CINE que mudaram na revisão usada a partir do Censo de 2024 (cursos de computação).
    /// Os Censos antigos são gravados com o código atual, para a série de formados ser comparável.
    /// </summary>
    private static readonly Dictionary<string, string> CodigosAntigos = new()
    {
        ["0613J01"] = "0681J01", // Jogos digitais
        ["0614C01"] = "0613C01", // Ciência da computação
        ["0614I01"] = "0613I01", // Inteligência artificial
        ["0615S01"] = "0612S01", // Segurança da informação
        ["0615S02"] = "0613S01", // Sistemas de informação
        ["0615S03"] = "0613S02", // Sistemas para internet
        ["0616E01"] = "0714E04", // Engenharia de computação (DCN Computação) → Engenharia de computação
        ["0616I01"] = "0613I02", // Internet das coisas
        ["0616S01"] = "0714S03", // Sistemas embarcados
        ["0617A01"] = "0681A01", // Agrocomputação
        ["0617C01"] = "0681C01", // Ciência de dados
        ["0617C02"] = "0681C02", // TIC em biociências e saúde
        ["0617C03"] = "0681C03", // Criação digital
        ["0199P01"] = "0119P01", // Programas de educação em definição
    };

    /// <summary>Código CINE usado a partir de 2024 (o próprio código, se não mudou).</summary>
    public static string CodigoAtual(string cine) => CodigosAntigos.GetValueOrDefault(cine, cine);

    public static IReadOnlyList<string> Codigos(string cboFamilia) =>
        Todos.TryGetValue(cboFamilia, out var codigos) ? codigos : [];

    public static bool TemCursoSuperior(string cboFamilia) => Todos.ContainsKey(cboFamilia);

    /// <summary>O curso (código CINE de 7 caracteres) forma para essa família?</summary>
    public static bool Pertence(string cboFamilia, string cine) =>
        Codigos(cboFamilia).Any(c => c.Length == 4 ? cine.StartsWith(c, StringComparison.Ordinal) : c == cine)
        && !(Excecoes.TryGetValue(cboFamilia, out var fora) && fora.Contains(cine));
}
