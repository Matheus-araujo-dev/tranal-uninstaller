using Tranal.Uninstaller.Core;

namespace Tranal.Uninstaller.Core.Localization;

/// <summary>
/// Os rotulos localizados da lista de sobras.
///
/// A interface grafica e a CLI consomem este metodo. Quando o texto do
/// motivo vivesse em cada uma das duas, elas divergiriam na primeira
/// traducao esquecida — e a regra do projeto e que a interpretacao fique
/// em um lugar so.
/// </summary>
public static class LeftoverLabels
{
    /// <summary>O rotulo do nivel de confianca ("Alta", "Media", "Baixa").</summary>
    /// <param name="confidence">A confianca da sobra.</param>
    public static string Confidence(LeftoverConfidence confidence) => Loc.Get(confidence switch
    {
        LeftoverConfidence.High => "Common.High",
        LeftoverConfidence.Medium => "Common.Medium",
        _ => "Common.Low",
    });

    /// <summary>
    /// O rotulo da nota de cinco niveis ("Muito bom", "Bom", "Duvidoso",
    /// "Mau", "Desconhecido").
    ///
    /// A nota e o que a pessoa le; a confianca e o que decide o que fica
    /// marcado. As duas coisas sao do mesmo julgamento, e por isso a tela e a
    /// linha de comando mostram a mesma palavra para a mesma sobra.
    /// </summary>
    /// <param name="rating">A nota da sobra.</param>
    public static string Rating(LeftoverRating rating) => Loc.Get(rating switch
    {
        LeftoverRating.VeryGood => "Common.Rating.VeryGood",
        LeftoverRating.Good => "Common.Rating.Good",
        LeftoverRating.Doubtful => "Common.Rating.Doubtful",
        LeftoverRating.Bad => "Common.Rating.Bad",
        _ => "Common.Rating.Unknown",
    });

    /// <summary>
    /// A frase que explica por que o item e sobra do programa.
    ///
    /// A chave e derivada do nome do membro do enum: um motivo novo no enum
    /// sem a frase correspondente no catalogo apareceria em branco na lista.
    /// </summary>
    /// <param name="reason">O motivo do julgamento.</param>
    public static string Reason(LeftoverReason reason) => Loc.Get(reason switch
    {
        LeftoverReason.InstallFolder => "Common.Reason.InstallFolder",
        LeftoverReason.ExplicitTarget => "Common.Reason.ExplicitTarget",
        LeftoverReason.ExactNameMatch => "Common.Reason.ExactNameMatch",
        LeftoverReason.VariantNameMatch => "Common.Reason.VariantNameMatch",
        LeftoverReason.SimilarNameMatch => "Common.Reason.SimilarNameMatch",
        LeftoverReason.SubfolderMatch => "Common.Reason.SubfolderMatch",
        LeftoverReason.RegistrySecondLevel => "Common.Reason.RegistrySecondLevel",
        LeftoverReason.ObsoleteStartMenu => "Common.Reason.ObsoleteStartMenu",
        LeftoverReason.ObsoleteShortcut => "Common.Reason.ObsoleteShortcut",
        LeftoverReason.OrphanedRegistryEntry => "Common.Reason.OrphanedRegistryEntry",
        LeftoverReason.History => "Common.Reason.History",
        LeftoverReason.ProcessTermination => "Common.Reason.ProcessTermination",
        LeftoverReason.InstallerLog => "Common.Reason.InstallerLog",
        LeftoverReason.StartupEntry => "Common.Reason.StartupEntry",
        LeftoverReason.WindowsUpdateFolder => "Common.Reason.WindowsUpdateFolder",
        LeftoverReason.UsedByOtherProgram => "Common.Reason.UsedByOtherProgram",
        LeftoverReason.Unknown => "Common.Reason.Unknown",
        _ => "Common.Reason.Unknown",
    });

    /// <summary>
    /// "usada também por: Steam, Core Keeper": os outros programas da pasta.
    /// Mostra ate tres nomes, porque uma pasta de fabricante pode ter dezenas.
    /// </summary>
    /// <param name="names">Os nomes dos outros programas.</param>
    public static string UsedBy(IReadOnlyList<string> names) => Loc.Get(
        "Leftover.UsedBy",
        string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" (+{names.Count - 3})" : string.Empty));
}
