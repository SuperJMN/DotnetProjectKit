using CSharpFunctionalExtensions;
using FluentAssertions;
using Serilog.Core;

namespace DotnetProjectKit.Tests;

public sealed class ApplicationInfoResolverTests : IDisposable
{
    private readonly string tempDir = Path.Combine(Path.GetTempPath(), $"DotnetProjectKit.Info.{Guid.NewGuid():N}");

    public ApplicationInfoResolverTests()
    {
        Directory.CreateDirectory(tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, "Default", null)]
    [InlineData("net9.0", "Default", null)]
    [InlineData("net10.0", "Specific", "https://example.org/a.png;https://example.org/b.png")]
    public void Resolve_EvaluatesConditionalMetadataForTheSelectedFramework(string? framework, string assembly, string? screenshots)
    {
        var path = Path.Combine(tempDir, "Sample.csproj");
        File.WriteAllText(path, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net9.0;net10.0</TargetFrameworks>
                <AssemblyName>Default</AssemblyName>
              </PropertyGroup>
              <PropertyGroup Condition="'$(TargetFramework)' == 'net10.0'">
                <AssemblyName>Specific</AssemblyName>
                <AppStreamScreenshots>https://example.org/a.png;https://example.org/b.png</AppStreamScreenshots>
              </PropertyGroup>
            </Project>
            """);

        var info = new ApplicationInfoResolver(framework).Resolve(path).Value;

        info.ExecutableName.Value.Should().Be(assembly);
        (info.AppStreamScreenshots?.Value).Should().Be(screenshots);
        (info.TargetFramework?.Value).Should().Be(framework);
    }

    [Theory]
    [InlineData("Sample.Desktop")]
    [InlineData("Sample-desktop")]
    [InlineData("Sample_desktop")]
    [InlineData("Sample desktop")]
    public void Resolve_NormalizesDisplayAndPackageButKeepsDesktopHostStartupClass(string assemblyName)
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["AssemblyName"] = assemblyName,
            ["Product"] = assemblyName,
            ["PackageId"] = assemblyName
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.DisplayName.Should().Be(new ResolvedValue<string>("Sample", ApplicationInfoSource.Convention));
        result.Value.PackageName.Should().Be(new ResolvedValue<string>("Sample", ApplicationInfoSource.Convention));
        result.Value.StartupWmClass.Should().Be(new ResolvedValue<string>(assemblyName, ApplicationInfoSource.Convention));
    }

    [Fact]
    public void Resolve_PreservesAssemblyNameAsExecutableNameUnlessExplicitlyOverridden()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["AssemblyName"] = "Sample.Desktop",
            ["Product"] = "Sample.Desktop"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.ExecutableName.Should().Be(new ResolvedValue<string>("Sample.Desktop", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_UsesOverrideThenConfigThenMsbuildThenConvention()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["AssemblyName"] = "Sample.Desktop",
            ["Product"] = "MSBuild Product",
            ["Version"] = "1.0.0"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(
            projectPath,
            overrides: new ApplicationInfoOverrides { DisplayName = "Override Name" },
            settings: new ApplicationInfoOverrides { Version = "2.0.0", PackageName = "config-package" },
            logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.DisplayName.Should().Be(new ResolvedValue<string>("Override Name", ApplicationInfoSource.Override));
        result.Value.PackageName.Should().Be(new ResolvedValue<string>("config-package", ApplicationInfoSource.Config));
        result.Value.Version.Should().Be(new ResolvedValue<string>("2.0.0", ApplicationInfoSource.Config));
        result.Value.ExecutableName.Should().Be(new ResolvedValue<string>("Sample.Desktop", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_UsesApplicationTitleForDisplayNameWhenAvailable()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["AssemblyName"] = "Sample.Desktop",
            ["Product"] = "Sample.Desktop",
            ["ApplicationTitle"] = "Sample Application",
            ["Title"] = "Sample Product"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.DisplayName.Should().Be(new ResolvedValue<string>("Sample Application", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_UsesTitleForDisplayNameWhenApplicationTitleIsMissing()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["AssemblyName"] = "Sample.Desktop",
            ["Product"] = "Sample.Desktop",
            ["Title"] = "Sample Product"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.DisplayName.Should().Be(new ResolvedValue<string>("Sample Product", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_UsesPackageDescriptionWhenDescriptionIsMissing()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["PackageDescription"] = "Sample package description"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.Description.Should().Be(new ResolvedValue<string>("Sample package description", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_IgnoresTheSdkDefaultPackageDescription()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["PackageDescription"] = "Package Description"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.Description.Should().BeNull();
    }

    [Fact]
    public void Resolve_ExposesTheApplicationId()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["ApplicationId"] = "io.github.example.sample"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.ApplicationId.Should().Be(new ResolvedValue<string>("io.github.example.sample", ApplicationInfoSource.Msbuild));
    }

    [Fact]
    public void Resolve_ExposesIconAndLogoSeparately()
    {
        var projectPath = WriteProject("Sample.Desktop.csproj");
        var projectDir = Path.GetDirectoryName(projectPath)!;
        var icon = Path.Combine(projectDir, "icon.png");
        var logo = Path.Combine(projectDir, "logo.png");
        File.WriteAllText(icon, "icon");
        File.WriteAllText(logo, "logo");
        var metadata = ProjectMetadata.FromValues(new Dictionary<string, string>
        {
            ["PackageIcon"] = "icon.png",
            ["ApplicationLogo"] = "logo.png"
        });
        var resolver = new ApplicationInfoResolver(new StubMetadataReader(metadata));

        var result = resolver.Resolve(projectPath, logger: Logger.None);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error : "");
        result.Value.Icon.Should().NotBeNull();
        result.Value.Icon!.Path.Should().Be(icon);
        result.Value.Logo.Should().NotBeNull();
        result.Value.Logo!.Path.Should().Be(logo);
    }

    private string WriteProject(string name)
    {
        var path = Path.Combine(tempDir, name);
        File.WriteAllText(path, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        return path;
    }

    private sealed class StubMetadataReader(ProjectMetadata metadata) : IProjectMetadataReader
    {
        public Result<ProjectMetadata> Read(FileInfo projectFile, ILogger logger)
        {
            return Result.Success(metadata);
        }
    }
}
