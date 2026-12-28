using System;
using System.Management;
using Tranal.Uninstaller.Core;
using Xunit;

namespace Tranal.Tests;

/// <summary>
/// O ponto de restauração do Windows mora em root\default (SystemRestore.CreateRestorePoint). Nenhum teste aqui cria
/// um ponto: só monta o pedido e confere a conta que decide se ele existe.
/// </summary>
public class PontoDeRestauracaoTests
{
    [Fact]
    public void PedidoEncontraAClasseEOMetodoDoWindows()
    {
        // O Windows Server (máquina do CI) não tem a restauração do sistema.
        using var busca = new ManagementObjectSearcher(@"\\.\root\default",
            "SELECT * FROM meta_class WHERE __CLASS = 'SystemRestore'");
        if (busca.Get().Count == 0) return;

        using var pedido = UninstallEngine.PedidoDePontoDeRestauracao("Tranal teste");

        Assert.Equal("Tranal teste", pedido["Description"]);
        Assert.Equal(12u, Convert.ToUInt32(pedido["RestorePointType"]));
        Assert.Equal(100u, Convert.ToUInt32(pedido["EventType"]));
    }

    [Theory]
    [InlineData(0u, 5u, 6u, true)]
    [InlineData(0u, null, 1u, true)]     // primeiro ponto do PC
    [InlineData(0u, 5u, 5u, false)]      // o Windows aceita, mas pula se já houve um nas últimas 24 h
    [InlineData(0u, null, null, false)]
    [InlineData(1058u, 5u, 6u, false)]   // serviço desligado
    public void SoDizQueCriouQuandoApareceUmPontoNovo(uint retorno, uint? antes, uint? depois, bool criado)
        => Assert.Equal(criado, UninstallEngine.PontoFoiCriado(retorno, antes, depois));
}
