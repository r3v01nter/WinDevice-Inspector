using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinDeviceInspector.App.Helpers;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class AudioUiAndIconReliabilityTests
{
    private static ImageSource CreateDummyFrozenBitmap()
    {
        var bmp = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Pbgra32, null, new byte[16 * 16 * 4], 16 * 4);
        bmp.Freeze();
        return bmp;
    }

    [Fact]
    public void GetOrLoadNonNull_DoesNotCacheNullOrThrow_AndSupportsConcurrentLoads()
    {
        var cache = new ConcurrentDictionary<string, Lazy<ImageSource>>(StringComparer.OrdinalIgnoreCase);

        // 1. Null loader must return null and NOT poison cache
        Assert.Null(NativeSystemIconProvider.GetOrLoadNonNull("k1", () => null, cache));
        Assert.Empty(cache);

        // 2. Throwing loader must return null and NOT throw
        Assert.Null(NativeSystemIconProvider.GetOrLoadNonNull("k2", () => throw new InvalidOperationException("boom"), cache));
        Assert.Empty(cache);

        // 3. Subsequent valid load for same key succeeds and freezes
        var img = NativeSystemIconProvider.GetOrLoadNonNull("k1", CreateDummyFrozenBitmap, cache);
        Assert.NotNull(img);
        Assert.True(img!.IsFrozen);
        Assert.Single(cache);

        // 4. Concurrent loads return frozen non-null ImageSource without exceptions
        Parallel.For(0, 32, i =>
        {
            var res = NativeSystemIconProvider.GetOrLoadNonNull($"concurrent:{i % 4}", CreateDummyFrozenBitmap, cache);
            Assert.NotNull(res);
            Assert.True(res!.IsFrozen);
        });
    }

    [Fact]
    public void GetAudioIconCore_FallsBackSafely_WhenDllOrStockLoadersFail()
    {
        var fallbackBmp = CreateDummyFrozenBitmap();

        // DLL loader returns null, class loader returns fallback
        var res1 = NativeSystemIconProvider.GetAudioIconCore(
            AudioIconKind.Speakers,
            dllLoader: (_, _) => null,
            stockLoader: (_, _, _) => null,
            classLoader: (guid, _) => guid == "c166523c-fe0c-4a94-a586-f1a80cfbbf3e" ? fallbackBmp : null);
        Assert.Same(fallbackBmp, res1);

        // DLL loader throws -> caught safely and returns null instead of crashing UI
        var res2 = NativeSystemIconProvider.GetAudioIconCore(
            AudioIconKind.Headphones,
            dllLoader: (_, _) => throw new System.ComponentModel.Win32Exception(2),
            stockLoader: (_, _, _) => null,
            classLoader: (_, _) => null);
        Assert.Null(res2);
    }

    [Fact]
    public void NativeSystemIconProvider_HostSystem32AudioIcons_LoadWithoutThrowing()
    {
        foreach (AudioIconKind kind in Enum.GetValues<AudioIconKind>())
        {
            var icon = NativeSystemIconProvider.GetAudioIcon(kind);
            Assert.NotNull(icon);
            Assert.True(icon!.IsFrozen);
            Assert.True(icon.Width >= 16 && icon.Height >= 16);
        }
    }

    [Fact]
    public void AudioCard_HasDefaultBadge_IsFalseWhenEmpty_AndDiagnosticCopyTextContainsKeyFields()
    {
        var nonDefault = new AudioDeviceCard
        {
            KindBadge = "Playback",
            Name = "Speakers (Realtek)",
            Subtitle = "Active",
            Status = "Active",
            DefaultBadge = string.Empty,
            FormatText = "48000 Hz · 24 bit · 2 ch",
            ManufacturerOrDriver = "Realtek",
            DeviceId = "{0.0.0.00000000}.{1111}"
        };
        Assert.False(nonDefault.HasDefaultBadge);
        Assert.Equal("-", nonDefault.DefaultBadgeDisplay);
        Assert.Contains("Speakers (Realtek)", nonDefault.DiagnosticCopyText);
        Assert.Contains("Default Role: None", nonDefault.DiagnosticCopyText);

        var isDefault = new AudioDeviceCard
        {
            KindBadge = "Playback",
            Name = "Headphones",
            Subtitle = "Default Playback · Active",
            Status = "Active",
            DefaultBadge = "Default Playback",
            FormatText = "48000 Hz",
            ManufacturerOrDriver = "USB Audio",
            DeviceId = "{0.0.0.00000000}.{2222}",
            ConnectionBusType = "USB"
        };
        Assert.True(isDefault.HasDefaultBadge);
        Assert.Equal("Default Playback", isDefault.DefaultBadgeDisplay);
        Assert.Contains("USB", isDefault.FormatAndBusSummary);
    }

    [Fact]
    public void IconCache_ReusesCachedBitmapsAcross100Endpoints_WithoutRepeatedExtraction()
    {
        var cache = new ConcurrentDictionary<string, Lazy<ImageSource>>(StringComparer.OrdinalIgnoreCase);
        int loadCalls = 0;

        for (int i = 0; i < 100; i++)
        {
            var kind = (AudioIconKind)(i % 7);
            var img = NativeSystemIconProvider.GetOrLoadNonNull(
                $"perf:{kind}",
                () =>
                {
                    Interlocked.Increment(ref loadCalls);
                    return CreateDummyFrozenBitmap();
                },
                cache);
            Assert.NotNull(img);
            Assert.True(img!.IsFrozen);
        }

        Assert.Equal(7, loadCalls);
    }

    [Fact]
    public void GetOrLoadNonNull_ConcurrentFirstAccess_InvokesLoaderExactlyOnce()
    {
        var cache = new ConcurrentDictionary<string, Lazy<ImageSource>>(StringComparer.OrdinalIgnoreCase);
        const int threadCount = 16;
        using var startGate = new Barrier(threadCount);
        int loadCalls = 0;
        var results = new ImageSource?[threadCount];

        var threads = new Thread[threadCount];
        for (int i = 0; i < threadCount; i++)
        {
            int idx = i;
            threads[i] = new Thread(() =>
            {
                startGate.SignalAndWait();
                results[idx] = NativeSystemIconProvider.GetOrLoadNonNull(
                    "single-flight-key",
                    () =>
                    {
                        Interlocked.Increment(ref loadCalls);
                        Thread.Sleep(25);
                        return CreateDummyFrozenBitmap();
                    },
                    cache);
            }) { IsBackground = true };
            threads[i].Start();
        }
        foreach (var t in threads)
            Assert.True(t.Join(TimeSpan.FromSeconds(10)), "Worker thread timed out.");

        Assert.Equal(1, loadCalls);
        Assert.All(results, r =>
        {
            Assert.NotNull(r);
            Assert.True(r!.IsFrozen);
            Assert.Same(results[0], r);
        });
    }
}
