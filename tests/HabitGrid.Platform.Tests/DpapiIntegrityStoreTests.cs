using FluentAssertions;
using HabitGrid.Platform.Security;

namespace HabitGrid.Platform.Tests;

public sealed class DpapiIntegrityStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hg-dpapi-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void SignAndVerify_RoundTrip_SucceedsAndPersistsKeyAcrossInstances()
    {
        var store1 = new DpapiIntegrityStore(_dir);
        var sig = store1.Sign("wallet.coins", "250");

        File.Exists(store1.KeyFilePath).Should().BeTrue();
        store1.Verify("wallet.coins", "250", sig).Should().BeTrue();

        // New instance pointing at same dataDir must load the same DPAPI-protected key.
        var store2 = new DpapiIntegrityStore(_dir);
        store2.Verify("wallet.coins", "250", sig).Should().BeTrue();
    }

    [Fact]
    public void Verify_DetectsTamperedValuePurposeOrSignature()
    {
        var store = new DpapiIntegrityStore(_dir);
        var sig = store.Sign("plan.isPlus", "true");

        store.Verify("plan.isPlus", "false", sig).Should().BeFalse();
        store.Verify("wallet.coins", "true", sig).Should().BeFalse();
        store.Verify("plan.isPlus", "true", sig + "A").Should().BeFalse();
        store.Verify("plan.isPlus", "true", null).Should().BeFalse();
        store.Verify("plan.isPlus", "true", "not-base64!!!").Should().BeFalse();
    }

    [Fact]
    public void Sign_PreventsConcatenationCollision()
    {
        var store = new DpapiIntegrityStore(_dir);
        var sig = store.Sign("ab", "c");

        store.Verify("a", "bc", sig).Should().BeFalse();
    }

    [Fact]
    public void HashPinAndVerifyPin_WorksWithUniqueSalts_AndRejectsWrongPin()
    {
        var hash1 = DpapiIntegrityStore.HashPin("2580");
        var hash2 = DpapiIntegrityStore.HashPin("2580");

        hash1.Should().NotBe(hash2, "mỗi lần băm phải dùng salt 16 byte ngẫu nhiên riêng");
        DpapiIntegrityStore.VerifyPin("2580", hash1).Should().BeTrue();
        DpapiIntegrityStore.VerifyPin("2580", hash2).Should().BeTrue();
        DpapiIntegrityStore.VerifyPin("0000", hash1).Should().BeFalse();
        DpapiIntegrityStore.VerifyPin("2580", "malformed").Should().BeFalse();
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
