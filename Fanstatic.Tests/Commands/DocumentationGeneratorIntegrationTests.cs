using Fanstatic.Commands.API;
using Fanstatic.Commands.API.APIModels;
using Fanstatic.Models;
using Serilog;
using Xunit;

namespace Fanstatic.Test.Commands;

/// <summary>Covers end-to-end generation of API documentation files.</summary>
public class DocumentationGeneratorIntegrationTests : CodeAnalysisTestBase
{
    /// <summary>Confirms that partial classes are merged into a single generated documentation file.</summary>
    [Fact]
    public async Task DocumentationGeneratorShouldMergePartialClasses()
    {
        // Arrange
        var partialTestPath = Path.Combine(Path.GetDirectoryName(TestProjectPath)!, "12-partial-classes");
        var outputPath = Path.Combine(Path.GetTempPath(), "test-docs-" + Guid.NewGuid().ToString("N")[..8]);

        var options = new ApiGeneratorOptions
        {
            SourceProjects = [partialTestPath],
            Output = "api",
            OutputPolicy = OutputPolicy.Delete
        };

        var logger = new LoggerConfiguration()
            .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        // Act
        var structure = await Analyzer.AnalyzeProjectAsync(partialTestPath);
        var generator = new DocumentationGenerator(outputPath, OutputPolicy.Delete, logger);

        // Assert - Before merging, we should have 3 partial class entries
        Assert.Equal(3, structure.AllClasses.Count(c => c.Name == "PartialTestClass"));

        // Generate documentation (this internally merges partial classes)
        await generator.GenerateDocumentationAsync(structure, options);

        // Check that the generated documentation exists
        var generatedFiles = Directory.GetFiles(outputPath, "*.md");
        Assert.NotEmpty(generatedFiles);

        // Check that there's only one file for the merged partial class
        var partialClassFiles = generatedFiles
            .Where(f => Path.GetFileName(f).Contains("PartialTestClass", StringComparison.Ordinal)).ToList();
        Assert.Single(partialClassFiles);

        // Read the generated file and verify it contains merged content
        var partialClassFile = partialClassFiles[0];
        var content = await File.ReadAllTextAsync(partialClassFile, TestContext.Current.CancellationToken);

        // Verify the source file parameter contains all three source files
        Assert.Contains("PartialClass1.cs", content, StringComparison.Ordinal);
        Assert.Contains("PartialClass2.cs", content, StringComparison.Ordinal);
        Assert.Contains("PartialClass3.cs", content, StringComparison.Ordinal);

        // Verify it contains content from all three partial files
        Assert.Contains("FirstMethod", content, StringComparison.Ordinal);
        Assert.Contains("SecondMethod", content, StringComparison.Ordinal);
        Assert.Contains("ThirdMethod", content, StringComparison.Ordinal);
        Assert.Contains("StaticMethod", content, StringComparison.Ordinal);

        Assert.Contains("FirstProperty", content, StringComparison.Ordinal);
        Assert.Contains("SecondProperty", content, StringComparison.Ordinal);
        Assert.Contains("ThirdProperty", content, StringComparison.Ordinal);

        Assert.Contains("FirstField", content, StringComparison.Ordinal);
        Assert.Contains("SecondField", content, StringComparison.Ordinal);
        Assert.Contains("ThirdField", content, StringComparison.Ordinal);

        // Cleanup
        Directory.Delete(outputPath, recursive: true);
    }

    /// <summary>Confirms that generated files include the source file in their front matter.</summary>
    [Fact]
    public async Task DocumentationGeneratorShouldIncludeSourceFileInFrontMatter()
    {
        // Arrange
        var outputPath = Path.Combine(Path.GetTempPath(), "test-docs-" + Guid.NewGuid().ToString("N")[..8]);

        var options = new ApiGeneratorOptions
        {
            SourceProjects = [TestProjectPath],
            Output = "api",
            OutputPolicy = OutputPolicy.Delete
        };

        var logger = new LoggerConfiguration()
            .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        // Act
        var structure = await Analyzer.AnalyzeProjectAsync(TestProjectPath);
        var generator = new DocumentationGenerator(outputPath, OutputPolicy.Delete, logger);
        await generator.GenerateDocumentationAsync(structure, options);

        // Assert
        var generatedFiles = Directory.GetFiles(outputPath, "*.md");
        Assert.NotEmpty(generatedFiles);

        // Check a few generated files to ensure they have the source parameter
        var sampleClassFile =
            generatedFiles.FirstOrDefault(f => Path.GetFileName(f).Contains("SampleClass", StringComparison.Ordinal));
        if (sampleClassFile != null)
        {
            var content = await File.ReadAllTextAsync(sampleClassFile, TestContext.Current.CancellationToken);
            Assert.Contains("source:", content, StringComparison.Ordinal);
            Assert.Contains("SampleClass.cs", content, StringComparison.Ordinal);
        }

        var userRecordFile =
            generatedFiles.FirstOrDefault(f => Path.GetFileName(f).Contains("UserRecord", StringComparison.Ordinal));
        if (userRecordFile != null)
        {
            var content = await File.ReadAllTextAsync(userRecordFile, TestContext.Current.CancellationToken);
            Assert.Contains("source:", content, StringComparison.Ordinal);
            Assert.Contains("SampleRecord.cs", content, StringComparison.Ordinal);
        }

        // Cleanup
        Directory.Delete(outputPath, recursive: true);
    }

    /// <summary>Confirms that same-named types in different namespaces, and a type named like its namespace,
    /// get distinct page URLs in the generated front matter instead of colliding title-based permalinks.</summary>
    [Fact]
    public async Task DocumentationGeneratorShouldEmitUniqueUrlsForSameNamedTypes()
    {
        // Arrange
        var outputPath = Path.Combine(Path.GetTempPath(), "test-docs-" + Guid.NewGuid().ToString("N")[..8]);

        var options = new ApiGeneratorOptions
        {
            Output = "api",
            OutputPolicy = OutputPolicy.Delete
        };

        var logger = new LoggerConfiguration().CreateLogger();

        var entryAlpha = new ClassInfo { Name = "Entry", FullName = "Alpha.Entry", Namespace = "Alpha", TypeKind = "class" };
        var entryBeta = new ClassInfo { Name = "Entry", FullName = "Beta.Entry", Namespace = "Beta", TypeKind = "class" };
        var buildClass = new ClassInfo { Name = "Build", FullName = "Build.Build", Namespace = "Build", TypeKind = "class" };

        var structure = new ProjectStructure
        {
            AllClasses = [entryAlpha, entryBeta, buildClass],
            NamespaceClasses = new Dictionary<string, List<ClassInfo>>
            {
                ["Alpha"] = [entryAlpha],
                ["Beta"] = [entryBeta],
                ["Build"] = [buildClass]
            }
        };

        var generator = new DocumentationGenerator(outputPath, OutputPolicy.Delete, logger);

        // Act
        await generator.GenerateDocumentationAsync(structure, options);

        // Assert
        var alphaEntry = await File.ReadAllTextAsync(Path.Combine(outputPath, "Alpha_Entry.md"),
            TestContext.Current.CancellationToken);
        var betaEntry = await File.ReadAllTextAsync(Path.Combine(outputPath, "Beta_Entry.md"),
            TestContext.Current.CancellationToken);
        var buildClassContent = await File.ReadAllTextAsync(Path.Combine(outputPath, "Build_Build.md"),
            TestContext.Current.CancellationToken);
        var buildNamespace = await File.ReadAllTextAsync(Path.Combine(outputPath, "Build.md"),
            TestContext.Current.CancellationToken);

        Assert.Contains("Url: \"/api/alpha/entry/\"", alphaEntry, StringComparison.Ordinal);
        Assert.Contains("Url: \"/api/beta/entry/\"", betaEntry, StringComparison.Ordinal);
        Assert.Contains("Url: \"/api/build/build/\"", buildClassContent, StringComparison.Ordinal);
        Assert.Contains("Url: \"/api/build/\"", buildNamespace, StringComparison.Ordinal);

        // Cleanup
        Directory.Delete(outputPath, recursive: true);
    }

    /// <summary>Confirms that the index reports the merged type count.</summary>
    [Fact]
    public async Task DocumentationGeneratorShouldGenerateCorrectCounts()
    {
        // Arrange
        var partialTestPath = Path.Combine(Path.GetDirectoryName(TestProjectPath)!, "12-partial-classes");
        var outputPath = Path.Combine(Path.GetTempPath(), "test-docs-" + Guid.NewGuid().ToString("N")[..8]);

        var options = new ApiGeneratorOptions
        {
            SourceProjects = [partialTestPath],
            Output = "api",
            OutputPolicy = OutputPolicy.Delete
        };

        var logger = new LoggerConfiguration()
            .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        // Act
        var structure = await Analyzer.AnalyzeProjectAsync(partialTestPath);
        var generator = new DocumentationGenerator(outputPath, OutputPolicy.Delete, logger);
        await generator.GenerateDocumentationAsync(structure, options);

        // Assert - Check the index file for correct counts
        var indexFile = Path.Combine(outputPath, "_index.md");
        Assert.True(File.Exists(indexFile));

        var indexContent = await File.ReadAllTextAsync(indexFile, TestContext.Current.CancellationToken);

        // Should show 1 unique type after merging (not 3 separate entries)
        Assert.Contains("1 type(s)", indexContent, StringComparison.Ordinal);

        // Cleanup
        Directory.Delete(outputPath, recursive: true);
    }

    /// <summary>Confirms that classes from multiple projects are combined and linked in the output.</summary>
    [Fact]
    public async Task DocumentationGeneratorShouldHandleMultipleProjects()
    {
        // Arrange
        var partialTestPath = Path.Combine(Path.GetDirectoryName(TestProjectPath)!, "12-partial-classes");
        var outputPath = Path.Combine(Path.GetTempPath(), "test-docs-" + Guid.NewGuid().ToString("N")[..8]);

        var options = new ApiGeneratorOptions
        {
            SourceProjects = [TestProjectPath, partialTestPath],
            Output = "api",
            OutputPolicy = OutputPolicy.Delete,
            ExternalLink = "github.com/user/repo"
        };

        var logger = new LoggerConfiguration()
            .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        // Act - Analyze multiple projects
        var analyzer = new CodeAnalyzer(logger);
        var structure1 = await analyzer.AnalyzeProjectAsync(TestProjectPath);
        var structure2 = await analyzer.AnalyzeProjectAsync(partialTestPath);

        // Combine structures manually (simulating what ApiGeneratorCommand does)
        var combinedStructure = new ProjectStructure();
        combinedStructure.AllClasses.AddRange(structure1.AllClasses);
        combinedStructure.AllClasses.AddRange(structure2.AllClasses);

        foreach (var kvp in structure1.NamespaceClasses)
        {
            combinedStructure.NamespaceClasses[kvp.Key] = kvp.Value;
        }

        foreach (var kvp in structure2.NamespaceClasses)
        {
            if (!combinedStructure.NamespaceClasses.ContainsKey(kvp.Key))
            {
                combinedStructure.NamespaceClasses[kvp.Key] = [];
            }

            combinedStructure.NamespaceClasses[kvp.Key].AddRange(kvp.Value);
        }

        var generator = new DocumentationGenerator(outputPath, OutputPolicy.Delete, logger);
        await generator.GenerateDocumentationAsync(combinedStructure, options);

        // Assert - Check that classes from both projects are included
        var generatedFiles = Directory.GetFiles(outputPath, "*.md");
        Assert.NotEmpty(generatedFiles);

        // Should have classes from both projects
        var sampleClassFile =
            generatedFiles.FirstOrDefault(f => Path.GetFileName(f).Contains("SampleClass", StringComparison.Ordinal));
        var partialClassFile = generatedFiles.FirstOrDefault(f =>
            Path.GetFileName(f).Contains("PartialTestClass", StringComparison.Ordinal));

        Assert.NotNull(sampleClassFile);
        Assert.NotNull(partialClassFile);

        // Check external links are included
        var sampleContent = await File.ReadAllTextAsync(sampleClassFile, TestContext.Current.CancellationToken);
        var partialContent = await File.ReadAllTextAsync(partialClassFile, TestContext.Current.CancellationToken);

        Assert.Contains("external_link: \"github.com/user/repo\"", sampleContent, StringComparison.Ordinal);
        Assert.Contains("external_link: \"github.com/user/repo\"", partialContent, StringComparison.Ordinal);

        // Check that source files are linked
        Assert.Contains("[SampleClass.cs](https://github.com/user/repo/blob/main/SampleClass.cs)", sampleContent,
            StringComparison.Ordinal);

        // For partial classes, should have multiple linked files
        Assert.Contains("[PartialClass1.cs](https://github.com/user/repo/blob/main/PartialClass1.cs)", partialContent,
            StringComparison.Ordinal);
        Assert.Contains("[PartialClass2.cs](https://github.com/user/repo/blob/main/PartialClass2.cs)", partialContent,
            StringComparison.Ordinal);
        Assert.Contains("[PartialClass3.cs](https://github.com/user/repo/blob/main/PartialClass3.cs)", partialContent,
            StringComparison.Ordinal);

        // Cleanup
        Directory.Delete(outputPath, recursive: true);
    }
}
