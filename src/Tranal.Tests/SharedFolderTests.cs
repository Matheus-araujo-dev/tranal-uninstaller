using System.Text.Json;
using Tranal.Uninstaller.Core;
using Tranal.Uninstaller.Core.Automation;
using Tranal.Uninstaller.Core.Discovery;
using Tranal.Uninstaller.Core.Localization;
using Tranal.Uninstaller.Core.Modules;
using Xunit;

namespace Tranal.Tests;

/// <summary>
/// A varredura nunca marca a pasta que outro programa instalado usa.
///
/// O caso real: remover um jogo da Steam devolvia a pasta inteira da Steam
/// marcada, porque o desinstalador do jogo e o proprio steam.exe. Aqui os
/// programas sao inventados e as pastas sao temporarias.
/// </summary>
[Collection("backups")]
public class SharedFolderTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly LeftoverScanOptions _moderado = new() { Mode = UninstallMode.Moderate };

    public SharedFolderTests() =>
        BackupManager.RootDirectoryOverride = Path.Combine(_temp.Root, "backups");

    public void Dispose()
    {
        BackupManager.RootDirectoryOverride = null;
        _temp.Dispose();
    }

    private static InstalledProgram Programa(
        string nome, string pasta = "", string desinstalador = "", string icone = "", string silencioso = "") => new()
    {
        DisplayName = nome,
        InstallLocation = pasta,
        UninstallString = desinstalador,
        QuietUninstallString = silencioso,
        DisplayIcon = icone,
        RegistryPath = @"LocalMachine\Teste\" + nome,
    };

    /// <summary>Uma loja de mentira com dois jogos, no formato da Steam.</summary>
    private (string Loja, string Jogo1, InstalledProgram[] Todos) Loja()
    {
        var loja = _temp.CreateSubFolder("Loja (x86) Zq");
        var jogo1 = _temp.CreateSubFolder(@"Loja (x86) Zq\jogos\Jogo Zq Um");
        var jogo2 = _temp.CreateSubFolder(@"Loja (x86) Zq\jogos\Jogo Zq Dois");
        var exe = $"\"{loja}\\loja.exe\" loja://uninstall/";

        return (loja, jogo1, new[]
        {
            Programa("Loja Zq", "", $"{loja}\\uninstall.exe", $"{loja}\\loja.exe"),
            Programa("Jogo Zq Um", jogo1, exe + "1"),
            Programa("Jogo Zq Dois", jogo2, exe + "2"),
        });
    }

    private static LeftoverItem Pasta(IEnumerable<LeftoverItem> itens, string caminho) =>
        Assert.Single(itens, i => i.Kind == "Pasta" && i.Path == caminho);

    [Fact]
    public void RemoverUmJogoNaoMarcaAPastaDaLoja()
    {
        var (loja, jogo, todos) = Loja();

        var itens = LeftoverScanner.Scan(todos[1], _moderado, null, todos);

        Assert.DoesNotContain(itens, i => i.Path == loja);

        // A pasta do proprio jogo continua marcada, mesmo morando dentro da loja.
        var propria = Pasta(itens, jogo);
        Assert.True(propria.Selected);
        Assert.Empty(propria.SharedWith);
        Assert.Equal(LeftoverReason.InstallFolder, propria.Reason);
    }

    [Fact]
    public void RemoverALojaMostraAPastaDesmarcadaComOsNomesDosJogos()
    {
        var (loja, _, todos) = Loja();

        var item = Pasta(LeftoverScanner.Scan(todos[0], _moderado, null, todos), loja);

        Assert.False(item.Selected);
        Assert.False(item.IsHighConfidence);
        Assert.Equal(LeftoverReason.UsedByOtherProgram, item.Reason);
        Assert.Equal(LeftoverRating.Bad, LeftoverRatings.Rate(item));
        Assert.Equal(new[] { "Jogo Zq Dois", "Jogo Zq Um" }, item.SharedWith.Order());
        Assert.Contains("Jogo Zq Um", item.Detail);
    }

    [Fact]
    public void JogoSemPastaRegistradaNaoMarcaAPastaDaLoja()
    {
        var (loja, _, todos) = Loja();
        todos[1].InstallLocation = string.Empty;

        var item = Pasta(LeftoverScanner.Scan(todos[1], _moderado, null, todos), loja);

        Assert.False(item.Selected);
        Assert.Contains("Loja Zq", item.SharedWith);
    }

    [Fact]
    public void MarcarTodosNaoMarcaAPastaAlheia()
    {
        var (loja, _, todos) = Loja();

        var itens = LeftoverScanner.Scan(todos[0], _moderado with { CheckAllLeftovers = true }, null, todos);

        Assert.False(Pasta(itens, loja).Selected);
    }

    [Theory]
    [InlineData("icone")]
    [InlineData("desinstalador")]
    [InlineData("silencioso")]
    [InlineData("pasta")]
    public void QualquerCaminhoRegistradoDoOutroProgramaProtegeAPasta(string campo)
    {
        // O nome da pasta tem espaco e os comandos vem sem aspas: cortar no
        // primeiro espaco perderia a referencia.
        var pasta = _temp.CreateSubFolder("Pacote Zq Alfa");
        var alvo = Programa("Pacote Zq Alfa", pasta);
        var outro = campo switch
        {
            "icone" => Programa("Vizinho Zq", icone: $@"{pasta}\sub dir\vizinho.ico,0"),
            "desinstalador" => Programa("Vizinho Zq", desinstalador: $@"{pasta}\sub dir\unins000.exe /SILENT"),
            "silencioso" => Programa("Vizinho Zq", silencioso: $@"{pasta}\sub dir\unins000.exe /S"),
            _ => Programa("Vizinho Zq", pasta.ToUpperInvariant() + @"\"),
        };

        var item = Pasta(LeftoverScanner.Scan(alvo, _moderado, null, new[] { alvo, outro }), pasta);

        Assert.False(item.Selected);
        Assert.Equal(new[] { "Vizinho Zq" }, item.SharedWith);
    }

    [Fact]
    public void QuemMoraAcimaOuTemNomeDePastaParecidoNaoBloqueia()
    {
        var pasta = _temp.CreateSubFolder(@"Zq\App");
        var alvo = Programa("App Zq Sozinho", pasta);

        var item = Pasta(LeftoverScanner.Scan(alvo, _moderado, null, new[]
        {
            alvo,
            Programa("De Cima", Path.GetDirectoryName(pasta)!),
            Programa("Parecido", pasta + "2"),
            Programa("Sem caminho", "", "MsiExec.exe /X{00000000-0000-0000-0000-000000000000}"),
        }), pasta);

        Assert.True(item.Selected);
        Assert.Empty(item.SharedWith);
    }

    [Fact]
    public void AMesmaEntradaENomeRepetidoNaoContamComoOutroPrograma()
    {
        var pasta = _temp.CreateSubFolder("Repetido Zq");
        var alvo = Programa("Repetido Zq", pasta);
        var relido = Programa("Repetido Zq", pasta);
        var outraVisao = Programa("REPETIDO ZQ", pasta);
        outraVisao.RegistryPath = @"CurrentUser\Teste\Repetido";

        var item = Pasta(LeftoverScanner.Scan(alvo, _moderado, null, new[] { relido, outraVisao }), pasta);

        Assert.True(item.Selected);
    }

    [Fact]
    public void OModoRapidoPulaAPastaAlheiaMesmoMarcada()
    {
        var item = new LeftoverItem
        {
            Kind = "Pasta", Path = @"C:\Zq\Loja", Selected = true, SharedConfirmed = true, SharedWith = new[] { "Outro" },
        };

        Assert.Empty(ExecutionPolicy.ItensDoModoRapido(new[] { item }));
    }

    [Fact]
    public void ARemocaoRecusaAPastaAlheiaSemConfirmacaoPropria()
    {
        var pasta = _temp.CreateSubFolder("Alheia Zq");
        var arquivo = Path.Combine(pasta, "do-outro.txt");
        File.WriteAllText(arquivo, "conteudo do outro programa");
        var item = new LeftoverItem { Kind = "Pasta", Path = pasta, Selected = true, SharedWith = new[] { "Outro Zq" } };
        var opcoes = new UninstallRemovalOptions { Backup = true, UseRecycleBin = false, DeferToNextRestart = false };

        var recusa = Assert.Single(UninstallEngine.RemoveLeftovers(new[] { item }, opcoes).Outcomes);

        Assert.Equal(RemovalStatus.Protected, recusa.Status);
        Assert.Contains("Outro Zq", recusa.Message);
        Assert.True(File.Exists(arquivo));

        // Recusada, ela tambem nao e copiada para o backup: a pasta de uma
        // loja de jogos tem centenas de gigabytes.
        Assert.Empty(BackupManager.List());
        Assert.False(UninstallEngine.BackupLeftovers(new[] { item }, "Zq", opcoes).Ok);

        // Com a confirmacao propria, a decisao e do usuario.
        item.SharedConfirmed = true;
        var aceite = Assert.Single(UninstallEngine.RemoveLeftovers(new[] { item }, opcoes).Outcomes);
        Assert.Equal(RemovalStatus.Removed, aceite.Status);
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public void ForcadaNaPastaDoProprioProgramaContinuaMarcada()
    {
        var (_, jogo, todos) = Loja();

        var alvo = Pasta(LeftoverScanner.ScanForced(jogo, _moderado, todos), jogo);

        Assert.True(alvo.Selected);
        Assert.Equal(LeftoverReason.ExplicitTarget, alvo.Reason);
    }

    [Fact]
    public void ForcadaNaPastaQueTemOutrosProgramasPedeConfirmacao()
    {
        var (loja, _, todos) = Loja();

        var alvo = Pasta(LeftoverScanner.ScanForced(loja, _moderado with { CheckAllLeftovers = true }, todos), loja);

        Assert.False(alvo.Selected);
        Assert.Equal(new[] { "Jogo Zq Dois", "Jogo Zq Um" }, alvo.SharedWith.Order());
    }

    [Fact]
    public void AGuardaSobreviveASessaoDeRetomada()
    {
        var item = new LeftoverItem { Kind = "Pasta", Path = @"C:\Zq", SharedWith = new[] { "Outro" } };

        var volta = JsonSerializer.Deserialize<LeftoverItem>(JsonSerializer.Serialize(item))!;

        Assert.True(volta.NeedsSharedConfirmation);
        Assert.Equal(new[] { "Outro" }, volta.SharedWith);
    }

    [Fact]
    public void SessaoAntigaERevistaAntesDeRetomar()
    {
        // Gravada por uma versao sem a guarda: a pasta da loja veio marcada.
        var (loja, jogo, todos) = Loja();
        var antigos = new[]
        {
            new LeftoverItem { Kind = "Pasta", Path = loja, Selected = true },
            new LeftoverItem { Kind = "Pasta", Path = jogo, Selected = true },
        };

        var revistos = SharedFolderGuard.Apply(antigos, new InstalledProgram { DisplayName = "Jogo Zq Um" }, todos);

        Assert.False(Pasta(revistos, loja).Selected);
        Assert.True(Pasta(revistos, jogo).Selected);
        Assert.Contains("SharedFolderGuard.Apply", RepoFiles.Read("src", "Tranal.Cli", "ResumeCommands.cs"));
    }

    [Fact]
    public void OContadorNaoCortaCaminhoSemAspasNoEspaco()
    {
        var analise = SharedReferenceCounter.Analyze(@"C:\Program Files\Zq App", new[]
        {
            Programa("Zq", desinstalador: @"C:\Program Files\Zq App\unins000.exe /SILENT"),
        });

        Assert.Equal(1, analise.ReferenceCount);
    }

    [Fact]
    public void ATelaPedeConfirmacaoPropriaEMarcarTodosNaoAContorna()
    {
        var arvore = RepoFiles.Read("src", "Tranal.Uninstaller", "Ui", "Shared", "LeftoversTree.xaml.cs");
        var assistente = RepoFiles.Read("src", "Tranal.Uninstaller", "Ui", "UninstallWizardWindow.xaml.cs");

        var mensagens = RepoFiles.Read("src", "Tranal.Uninstaller", "Ui", "UserMessages.cs");

        Assert.Contains("SharedFolderGuard.Mark(item", arvore);
        Assert.Contains("UserMessages.ConfirmShared", arvore);
        Assert.Contains("Leftovers.Confirm.Shared", mensagens);
        Assert.Contains("selected && !item.NeedsSharedConfirmation", assistente);
    }

    [Fact]
    public void ARevisaoAvancadaMostraOOutroProgramaESoRemoveComAConfirmacao()
    {
        var pasta = _temp.CreateSubFolder("Alheia Zq Dois");
        var arquivo = Path.Combine(pasta, "do-outro.txt");
        File.WriteAllText(arquivo, "conteudo do outro programa");
        var alvo = Programa("Alheia Zq Dois", pasta);
        var outro = Programa("Vizinho Zq", desinstalador: $@"{pasta}\sub\unins000.exe");
        var opcoes = new UninstallRemovalOptions { Backup = false, UseRecycleBin = false, DeferToNextRestart = false };

        var sobras = LeftoverScanner.Scan(alvo, _moderado, null, new[] { alvo, outro });
        var candidato = Assert.Single(
            AdvancedUninstallReviewBuilder.Build(new TracedInstall { ProgramName = "Alheia Zq Dois" }, sobras).Unlogged,
            c => c.Item.Path == pasta);

        Assert.StartsWith(LeftoverLabels.UsedBy(new[] { "Vizinho Zq" }), candidato.Detail);

        // "Nao" na pergunta: continua desmarcada. Marcada por fora, e recusada.
        LeftoverItem? perguntado = null;
        Assert.False(SharedFolderGuard.Mark(candidato.Item, i => { perguntado = i; return false; }));
        Assert.Same(candidato.Item, perguntado);
        Assert.False(candidato.Item.Selected);
        candidato.Item.Selected = true;
        Assert.Equal(RemovalStatus.Protected,
            Assert.Single(UninstallEngine.RemoveLeftovers(new[] { candidato.Item }, opcoes).Outcomes).Status);
        Assert.True(File.Exists(arquivo));

        // Desmarcar esquece a confirmacao: marcar de novo pergunta de novo.
        Assert.True(SharedFolderGuard.Mark(candidato.Item, _ => true));
        SharedFolderGuard.Unmark(candidato.Item);
        Assert.True(candidato.Item.NeedsSharedConfirmation);

        Assert.True(SharedFolderGuard.Mark(candidato.Item, _ => true));
        Assert.Equal(RemovalStatus.Removed,
            Assert.Single(UninstallEngine.RemoveLeftovers(new[] { candidato.Item }, opcoes).Outcomes).Status);
    }

    [Fact]
    public void OItemSemOutroProgramaEMarcadoSemPergunta()
    {
        var item = new LeftoverItem { Kind = "Pasta", Path = @"C:\Zq", Selected = false };

        Assert.True(SharedFolderGuard.Mark(item, _ => throw new InvalidOperationException("nao devia perguntar")));
        Assert.True(item.Selected);
    }

    [Fact]
    public void AJanelaDeRevisaoEntregaOProprioItemAoMotor()
    {
        // Refazer o item campo a campo perdia a guarda, e a pasta alheia saia.
        var revisao = RepoFiles.Read("src", "Tranal.Uninstaller", "Ui", "TracedReviewWindow.xaml.cs");

        Assert.DoesNotContain("new LeftoverItem", revisao);
        Assert.Contains("SharedFolderGuard.Mark(Item", revisao);
        Assert.Contains("UserMessages.ConfirmShared", revisao);
        Assert.Contains("row.Item?.NeedsSharedConfirmation != true", revisao);
    }

    [Fact]
    public void SoEDesregistradaADllQueVaiMesmoSair()
    {
        const string propria = @"C:\Zq\App\bin\propria.dll";
        const string alheia = @"C:\Zq\Loja\alheia.dll";
        const string desmarcada = @"C:\Zq\Fica\desmarcada.dll";
        const string solta = @"C:\Zq\Solta\solta.dll";
        const string parecida = @"C:\Zq\App2\parecida.dll";
        const string sistema = @"C:\Windows\System32\zq.dll";
        var loja = new LeftoverItem { Kind = "Pasta", Path = @"C:\Zq\Loja", SharedWith = new[] { "Outro Zq" } };
        var sobras = new[]
        {
            new LeftoverItem { Kind = "Pasta", Path = @"C:\Zq\App\" },
            loja,
            new LeftoverItem { Kind = "Pasta", Path = @"C:\Zq\Fica", Selected = false },
            new LeftoverItem { Kind = "Arquivo", Path = solta },
            new LeftoverItem { Kind = "Pasta", Path = Environment.SystemDirectory },
        };
        var dlls = new[] { propria, alheia, desmarcada, solta, parecida, sistema };

        Assert.Equal(new[] { propria, solta }, ComUnregister.LeavingDlls(dlls, sobras));
        Assert.Empty(ComUnregister.LeavingDlls(dlls, null));

        // O tipo de arquivo preservado nas preferencias fica no disco.
        var preserva = new FileTypeFilter(new[] { RemovalFileKind.Library });
        Assert.Equal(new[] { propria }, ComUnregister.LeavingDlls(dlls, sobras, preserva));

        // Com a confirmacao propria a pasta sai, e a DLL dela sai junto.
        loja.SharedConfirmed = true;
        Assert.Contains(alheia, ComUnregister.LeavingDlls(dlls, sobras));
    }
}
