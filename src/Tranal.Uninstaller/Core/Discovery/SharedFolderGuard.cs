using System;
using System.Collections.Generic;
using System.Linq;
using Tranal.Uninstaller.Core.Localization;

namespace Tranal.Uninstaller.Core.Discovery;

/// <summary>
/// A guarda da pasta alheia: a pasta em que outro programa instalado mora
/// nunca vem marcada para remocao.
///
/// O caso que motivou a regra: o desinstalador de um jogo da Steam e o
/// proprio <c>steam.exe</c>, e a varredura devolvia a pasta inteira da Steam
/// marcada, com os outros jogos dentro.
///
/// So conta quem mora NA pasta ou ABAIXO dela
/// (<see cref="SharedReferenceCounter.LivesIn"/>). Quem mora acima nao
/// bloqueia: a Steam nao impede a remocao da pasta de um jogo.
///
/// O disco nao e conferido de proposito: um disco desligado nao prova que o
/// outro programa saiu. Na duvida, a pasta fica.
/// </summary>
public static class SharedFolderGuard
{
    /// <summary>
    /// Todos os programas registrados, inclusive os componentes do sistema e
    /// as entradas sem desinstalador: escondidos da lista principal, eles
    /// tambem quebram quando a pasta some.
    /// </summary>
    public static IReadOnlyList<InstalledProgram> ReadInstalled() =>
        ProgramScanner.Scan(new ProgramScanner.ScanOptions
        {
            IncludeSystemComponents = true,
            IncludeEntriesWithoutUninstaller = true,
        });

    /// <summary>
    /// Desmarca as pastas que outro programa usa e escreve nelas o nome do
    /// outro. Os demais itens voltam como chegaram.
    /// </summary>
    /// <param name="items">As sobras encontradas.</param>
    /// <param name="program">O programa que esta sendo removido.</param>
    /// <param name="installed">Os programas instalados; sem eles, le o registro.</param>
    public static List<LeftoverItem> Apply(
        IEnumerable<LeftoverItem> items,
        InstalledProgram program,
        IReadOnlyList<InstalledProgram>? installed = null)
    {
        var lista = items.ToList();
        if (!lista.Any(i => i.Kind == "Pasta")) return lista;

        var outros = (installed ?? ReadInstalled())
            .Where(p => p is not null && !IsSameProgram(p, program))
            .ToList();

        return lista.Select(item => Check(item, outros)).ToList();
    }

    /// <summary>
    /// Marca o item para remocao. A pasta que outro programa usa so e marcada
    /// quando a pergunta propria dela volta com "sim".
    /// </summary>
    /// <param name="item">A sobra.</param>
    /// <param name="confirm">A pergunta ao usuario, com o nome do outro programa.</param>
    /// <returns>False quando o usuario recusou e o item continua desmarcado.</returns>
    public static bool Mark(LeftoverItem item, Func<LeftoverItem, bool> confirm)
    {
        if (item.NeedsSharedConfirmation)
        {
            if (!confirm(item)) return false;

            item.SharedConfirmed = true;
        }

        item.Selected = true;
        return true;
    }

    /// <summary>Desmarca o item e esquece a confirmacao dada antes.</summary>
    public static void Unmark(LeftoverItem item)
    {
        item.Selected = false;
        item.SharedConfirmed = false;
    }

    /// <summary>
    /// Os instalados sem o programa que o usuario apontou na desinstalacao
    /// forcada: o alvo costuma continuar registrado, e nao pode contar como
    /// "outro" dentro da propria pasta.
    ///
    /// O apontado e o que mora mais perto do alvo, na pasta dele ou acima.
    /// Quando dois programas de nomes diferentes empatam, nao da para saber
    /// qual e, e nenhum sai da lista: a pasta pede confirmacao.
    /// </summary>
    /// <param name="target">O arquivo ou a pasta apontada.</param>
    /// <param name="installed">Os programas instalados.</param>
    internal static IReadOnlyList<InstalledProgram> WithoutTarget(
        string target, IReadOnlyList<InstalledProgram> installed)
    {
        var maisPerto = installed
            .Select(p => (Program: p, Home: LeftoverScanner.CandidateInstallFolders(p).FirstOrDefault() ?? string.Empty))
            .Where(x => SharedReferenceCounter.IsInside(target, x.Home))
            .GroupBy(x => x.Home.Length)
            .OrderByDescending(g => g.Key)
            .FirstOrDefault()?
            .Select(x => x.Program)
            .ToList();

        if (maisPerto is null || maisPerto.Any(p => !IsSameProgram(p, maisPerto[0]))) return installed;

        return installed.Where(p => !IsSameProgram(p, maisPerto[0])).ToList();
    }

    /// <summary>
    /// True quando as duas entradas sao do mesmo programa: a mesma chave de
    /// registro, ou o mesmo nome (o Windows guarda entradas repetidas do
    /// mesmo produto em chaves diferentes).
    /// </summary>
    private static bool IsSameProgram(InstalledProgram a, InstalledProgram b) =>
        ReferenceEquals(a, b)
        || string.Equals(a.DisplayName.Trim(), b.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase)
        || (a.RegistryPath.Length > 0 && a.View == b.View
            && string.Equals(a.RegistryPath, b.RegistryPath, StringComparison.OrdinalIgnoreCase));

    /// <summary>Confere um item contra os outros programas.</summary>
    private static LeftoverItem Check(LeftoverItem item, List<InstalledProgram> outros)
    {
        // O que o usuario ja confirmou para este item nao e refeito.
        if (item.Kind != "Pasta" || item.SharedConfirmed) return item;

        var donos = outros
            .Where(p => SharedReferenceCounter.LivesIn(p, item.Path))
            .Select(p => p.DisplayName.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (donos.Count == 0) return item;

        var usada = LeftoverLabels.UsedBy(donos);

        return new LeftoverItem
        {
            Kind = item.Kind,
            Path = item.Path,
            Detail = item.Detail.Length == 0 ? usada : $"{item.Detail} · {usada}",
            Selected = false,
            Confidence = LeftoverConfidence.Low,
            Reason = LeftoverReason.UsedByOtherProgram,
            OtherAccount = item.OtherAccount,
            ConfidenceCriteria = item.ConfidenceCriteria,
            MayContainUserData = item.MayContainUserData,
            SharedWith = donos,
        };
    }
}
