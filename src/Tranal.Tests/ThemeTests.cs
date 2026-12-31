using Tranal.Uninstaller.Core.Appearance;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
using System.Text.RegularExpressions;
using Xunit;

namespace Tranal.Tests;

/// <summary>
/// Paridade entre os dois temas.
///
/// O defeito que motivou estes testes: seis textos usavam
/// <c>Foreground="White"</c> fixo (titulo da barra lateral, cabecalho do
/// modulo, cabecalho de grupo, painel generico, modo cacador e assistente).
/// No tema escuro ficavam corretos; no tema claro o branco sobre superficie
/// clara deixava o texto invisivel. Como as duas cores sao fixas no XAML,
/// nenhum teste de cobertura de codigo pegaria isso — e a barra lateral
/// continuava clara, o que fez o defeito parecer outro.
/// </summary>
public class ThemeTests
{
    private static readonly Regex KeyPattern = new(
        "x:Key\\s*=\\s*\"(?<key>[^\"]+)\"", RegexOptions.Compiled);

    private static readonly Regex DynamicResourcePattern = new(
        "DynamicResource\\s+(?<key>[A-Za-z0-9_.]+)", RegexOptions.Compiled);

    private static readonly Regex StaticResourcePattern = new(
        "StaticResource\\s+(?<key>[A-Za-z0-9_.]+)", RegexOptions.Compiled);

    private static readonly Regex CommentPattern = new(
        "<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex HardColorPattern = new(
        "Foreground\\s*=\\s*\"(?<color>White|Black|Red|Lime|Blue|Yellow|Cyan|Magenta|Gray|Grey)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Fact]
    public void OsDoisTemasDeclaramAsMesmasChaves()
    {
        var dark = ReadThemeKeys("Dark.xaml");
        var light = ReadThemeKeys("Light.xaml");

        Assert.NotEmpty(dark);
        Assert.NotEmpty(light);

        var faltandoNoClaro = dark.Where(k => !light.Contains(k)).OrderBy(k => k).ToList();
        var faltandoNoEscuro = light.Where(k => !dark.Contains(k)).OrderBy(k => k).ToList();

        Assert.True(faltandoNoClaro.Count == 0,
            $"Chaves ausentes no tema claro: {string.Join(", ", faltandoNoClaro)}");
        Assert.True(faltandoNoEscuro.Count == 0,
            $"Chaves ausentes no tema escuro: {string.Join(", ", faltandoNoEscuro)}");
    }

    [Fact]
    public void TodaChaveDeRecursoUsadaNoXamlExisteNosDoisTemas()
    {
        var available = ReadResourceKeys();

        var faltando = new List<string>();

        foreach (var xaml in EnumerateXamlFiles())
        {
            var text = File.ReadAllText(xaml);
            text = CommentPattern.Replace(text, string.Empty);

            foreach (Match match in DynamicResourcePattern.Matches(text))
            {
                var key = match.Groups["key"].Value;
                if (!available.Contains(key)) faltando.Add($"{Path.GetFileName(xaml)}: DynamicResource {key}");
            }

            foreach (Match match in StaticResourcePattern.Matches(text))
            {
                var key = match.Groups["key"].Value;
                if (!available.Contains(key)) faltando.Add($"{Path.GetFileName(xaml)}: StaticResource {key}");
            }
        }

        Assert.True(faltando.Count == 0,
            "Recursos usados no XAML e inexistentes nos temas:\n" + string.Join("\n", faltando.Distinct()));
    }

    /// <summary>
    /// Fora dos dicionarios de tema, nenhuma cor de texto pode ser fixa:
    /// ela nao acompanha a troca de tema. O texto sobre dourado (botao
    /// selecionado) vive dentro do proprio dicionario e continua valido.
    /// </summary>
    [Fact]
    public void NenhumaCorDeTextoFixaForaDosDicionariosDeTema()
    {
        var found = new List<string>();

        foreach (var xaml in EnumerateXamlFiles())
        {
            if (xaml.Contains(@"\Themes\")) continue;

            var text = File.ReadAllText(xaml);
            text = CommentPattern.Replace(text, string.Empty);
            foreach (Match match in HardColorPattern.Matches(text))
            {
                found.Add($"{Path.GetFileName(xaml)}: Foreground=\"{match.Groups["color"].Value}\"");
            }
        }

        Assert.True(found.Count == 0,
            "Cores de texto fixas (quebram no tema claro):\n" + string.Join("\n", found.Distinct()));
    }

    [Fact]
    public void OTituloDoPainelUsaBrushDeTitulo()
    {
        // Regressao do defeito corrigido: o titulo da barra lateral precisa
        // seguir o tema, e nao ficar branco fixo.
        var main = File.ReadAllText(FindProjectFile("MainWindow.xaml"));
        Assert.Contains("TitleTextBrush", main);
        Assert.DoesNotContain("Foreground=\"White\"", main);
    }

    /// <summary>
    /// Uma cor de fundo nao pode pintar texto.
    ///
    /// Regressao do defeito encontrado nesta rodada: os rotulos de grupo da
    /// barra lateral usavam <c>GroupHeaderBrush</c> (que e a cor de fundo do
    /// cabecalho de grupo) como <c>Foreground</c>. A chave existia nos dois
    /// temas, entao nenhum teste acusou nada — mas o texto ficava invisivel
    /// na tela.
    ///
    /// A regra: so os brushes de texto (o nome comeca com "Text", "Title" ou
    /// "TitleText") podem ser usados como <c>Foreground</c>.
    /// </summary>
    [Fact]
    public void CorDeFundoNaoPodePintarTexto()
    {
        var pattern = new Regex(
            "Foreground\\s*=\\s*\"\\{DynamicResource\\s+(?<key>[A-Za-z0-9_.]+)\\}",
            RegexOptions.Compiled);

        var found = new List<string>();

        foreach (var xaml in EnumerateXamlFiles())
        {
            if (xaml.Contains(@"\Themes\")) continue;

            var text = File.ReadAllText(xaml);
            text = CommentPattern.Replace(text, string.Empty);

            foreach (Match match in pattern.Matches(text))
            {
                var key = match.Groups["key"].Value;

                var isTextBrush = key.Contains("Text", StringComparison.Ordinal);
                if (!isTextBrush)
                {
                    found.Add($"{Path.GetFileName(xaml)}: Foreground usa '{key}', que nao e um brush de texto");
                }
            }
        }

        Assert.True(found.Count == 0,
            "Brushes de fundo usados como cor de texto:\n" + string.Join("\n", found.Distinct()));
    }

    /// <summary>
    /// Tudo o que a interface pode referenciar: as cores dos dois temas
    /// (Themes/Dark.xaml e Themes/Light.xaml) e os estilos compartilhados
    /// (Themes/Styles.xaml).
    /// </summary>
    private static HashSet<string> ReadResourceKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in new[] { "Dark.xaml", "Light.xaml", "Styles.xaml" })
            keys.UnionWith(ReadThemeKeys(file));
        return keys;
    }

    private static HashSet<string> ReadThemeKeys(string fileName)
    {
        var path = FindProjectFile(Path.Combine("Themes", fileName));
        var text = File.ReadAllText(path);

        return KeyPattern.Matches(text)
            .Select(m => m.Groups["key"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> EnumerateXamlFiles()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);

        return Directory.EnumerateFiles(root!, "*.xaml", SearchOption.AllDirectories)
            .Where(p => !p.Contains(@"\obj\") && !p.Contains(@"\bin\") && !p.Contains(@"\publish\"))
            .OrderBy(p => p, StringComparer.Ordinal);
    }

    private static string FindProjectFile(string relative)
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);
        return Path.Combine(root!, "src", "Tranal.Uninstaller", relative);
    }

    private static string? FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tranal.Uninstaller.slnx"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    /// <summary>
    /// A paleta oficial: preto, branco, cinza, amarelo e dourado; vermelho so
    /// em erro e verde so em sucesso. Azul, roxo e cinza azulado nao entram.
    /// </summary>
    [Fact]
    public void NenhumaCorDaInterfaceSaiDaPaletaOficial()
    {
        var raiz = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(raiz, "src", "Tranal.Uninstaller", "Themes")))
            raiz = Path.GetDirectoryName(raiz) ?? throw new DirectoryNotFoundException("src");

        var fontes = Directory.EnumerateFiles(
                Path.Combine(raiz, "src", "Tranal.Uninstaller"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

        var fora = new List<string>();
        var lidas = 0;

        foreach (var arquivo in fontes)
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                File.ReadAllText(arquivo), "[\">:]\\s*#(?:[0-9A-Fa-f]{2})?([0-9A-Fa-f]{6})\\b"))
            {
                lidas++;
                var hex = m.Groups[1].Value;
                var r = Convert.ToInt32(hex[..2], 16);
                var g = Convert.ToInt32(hex[2..4], 16);
                var b = Convert.ToInt32(hex[4..], 16);

                // O azul nunca pode ser o canal mais forte: e o que pega azul,
                // roxo e o cinza que puxa para o azul.
                if (b > Math.Max(r, g)) fora.Add($"{Path.GetFileName(arquivo)}: #{hex}");
            }
        }

        Assert.True(lidas > 100, $"so {lidas} cores lidas: a busca quebrou");
        Assert.Empty(fora);
    }

    /// <summary>No modo daltonico, cada par de sinais se separa pelo brilho.</summary>
    [Theory]
    [InlineData(ColorVisionMode.Protanopia)]
    [InlineData(ColorVisionMode.Deuteranopia)]
    [InlineData(ColorVisionMode.Tritanopia)]
    public void ModoDaltonicoSeparaTodosOsSinaisPeloBrilho(ColorVisionMode modo)
    {
        var cores = HighlightPalette.All.Select(k => ColorBlindPalette.HighlightHexOf(k, modo)).ToList();

        for (var i = 0; i < cores.Count; i++)
            for (var j = i + 1; j < cores.Count; j++)
                Assert.True(ColorBlindPalette.DistinguishesByLuminance(cores[i], cores[j], 0.12),
                    $"{cores[i]} x {cores[j]}");
    }
}
