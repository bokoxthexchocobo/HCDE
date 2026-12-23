namespace HCDE.Client.Tests;

public class VmGameConfigSearchPathsTests
{
    [Fact]
    public void Collect_SelectsTheCurrentPlatformWithoutInjectingUnixPathsOnWindows()
    {
        var paths = VmGameConfigSearchPaths.Collect("/home/test", "/data");
        Assert.Contains("$PROGDIR", paths);
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains("$HOME", paths);
            Assert.DoesNotContain("/data/games/doom", paths);
        }
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            Assert.Contains("/data/games/doom", paths);
        else if (OperatingSystem.IsMacOS()) Assert.Contains("/home/test", paths);
    }

    [Fact]
    public void Collect_IncludesLinuxSharePaths()
    {
        var paths = VmGameConfigSearchPaths.CollectUnixSearchPaths("/data", "/usr/share", "/usr/local/share");
        Assert.Contains("$PROGDIR", paths);
        Assert.Contains("/data/games/gzdoom", paths);
        Assert.Contains("/usr/share/games/doom", paths);
    }
}
