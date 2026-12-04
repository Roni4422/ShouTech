using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = FindRoot();
var docs = Path.Combine(root, "docs");
Directory.CreateDirectory(docs);
var tracked = Git(root, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
// Index every tracked C# source area, including tests, tools and the
// background worker. This makes the dependency map useful for end-to-end
// change-impact analysis rather than only the desktop production projects.
// Archive snapshots are excluded: they are historical copies, not active
// source dependencies.
var sourcePaths = tracked.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
    .Where(p => !p.Split('/').Any(s => s is "bin" or "obj" or "archive"))
    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();

var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
SyntaxTree[] syntaxTrees = sourcePaths.Select(p => CSharpSyntaxTree.ParseText(
    File.ReadAllText(Path.Combine(root, p)), parseOptions, p)).ToArray();

var platformAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [];
var references = platformAssemblies.Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(p => MetadataReference.CreateFromFile(p)).ToArray();
var compilation = CSharpCompilation.Create(
    "ShouTech.Repository.SemanticIndex",
    syntaxTrees,
    references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
        nullableContextOptions: NullableContextOptions.Enable));

var declarationFiles = new Dictionary<ISymbol, SortedSet<string>>(SymbolEqualityComparer.Default);
foreach (SyntaxTree tree in syntaxTrees)
{
    var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
    SyntaxNode rootNode = await tree.GetRootAsync();
    foreach (var node in rootNode.DescendantNodesAndSelf())
    {
        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or
            MethodDeclarationSyntax or PropertyDeclarationSyntax or EventDeclarationSyntax or
            FieldDeclarationSyntax or ConstructorDeclarationSyntax)
        {
            var symbol = model.GetDeclaredSymbol(node);
            if (symbol is not null && node.GetLocation().GetLineSpan().Path is { Length: > 0 } path)
            {
                var key = symbol.OriginalDefinition;
                if (!declarationFiles.TryGetValue(key, out var files))
                    declarationFiles[key] = files = new(StringComparer.OrdinalIgnoreCase);
                files.Add(path.Replace('\\', '/'));
            }
        }
    }
}

var edges = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var resolvedSymbols = 0;
foreach (SyntaxTree tree in syntaxTrees)
{
    var source = tree.FilePath.Replace('\\', '/');
    var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
    SyntaxNode rootNode = await tree.GetRootAsync();
    foreach (var node in rootNode.DescendantNodes())
    {
        if (node is not (TypeSyntax or ObjectCreationExpressionSyntax or
            AttributeSyntax or InvocationExpressionSyntax))
            continue;
        var symbol = model.GetSymbolInfo(node).Symbol;
        if (symbol is null) continue;
        resolvedSymbols++;
        symbol = symbol.OriginalDefinition;
        if (declarationFiles.TryGetValue(symbol, out var targets))
        {
            foreach (var target in targets)
                if (!target.Equals(source, StringComparison.OrdinalIgnoreCase))
                    AddEdge(edges, source, target);
        }
        else if (symbol.ContainingType is { } containing &&
                 declarationFiles.TryGetValue(containing.OriginalDefinition, out var containingFiles))
        {
            foreach (var target in containingFiles)
                if (!target.Equals(source, StringComparison.OrdinalIgnoreCase))
                    AddEdge(edges, source, target);
        }
    }
}

var xamlFiles = tracked.Where(p => p.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
var xamlEdges = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var typeMap = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
foreach (SyntaxTree tree in syntaxTrees)
{
    var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
    SyntaxNode node = await tree.GetRootAsync();
    foreach (var type in node.DescendantNodesAndSelf().OfType<BaseTypeDeclarationSyntax>())
    {
        if (model.GetDeclaredSymbol(type) is INamedTypeSymbol symbol)
        {
            var key = symbol.ToDisplayString();
            if (!typeMap.TryGetValue(key, out var files))
                typeMap[key] = files = new(StringComparer.OrdinalIgnoreCase);
            files.Add(tree.FilePath.Replace('\\', '/'));
        }
    }
}

var xamlDocs = new Dictionary<string, XDocument>(StringComparer.OrdinalIgnoreCase);
foreach (var path in xamlFiles)
{
    try { xamlDocs[path] = XDocument.Load(Path.Combine(root, path)); }
    catch { }
}
var resourceDefinitions = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
foreach (var (path, xml) in xamlDocs)
{
    foreach (var element in xml.Descendants())
    {
        var key = element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;
        if (string.IsNullOrWhiteSpace(key)) continue;
        if (!resourceDefinitions.TryGetValue(key, out var owners))
            resourceDefinitions[key] = owners = new(StringComparer.OrdinalIgnoreCase);
        owners.Add(path.Replace('\\', '/'));
    }
}

var xamlClassLinks = 0;
var resourceLinks = 0;
var xamlSourceLinks = 0;
var resourceUse = new Regex(@"\{\s*(?:StaticResource|DynamicResource)\s+(?:ResourceKey\s*=\s*)?([^\s,}]+)", RegexOptions.Compiled);
foreach (var (path, xml) in xamlDocs)
{
    var full = Path.Combine(root, path);
    var source = path.Replace('\\', '/');
    var className = xml.Root?.Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;
    if (!string.IsNullOrWhiteSpace(className) && typeMap.TryGetValue(className, out var codePaths))
    {
        foreach (var codePath in codePaths)
            AddEdge(xamlEdges, source, codePath);
        xamlClassLinks += codePaths.Count;
    }

    foreach (var attr in (xml.Root?.DescendantsAndSelf() ?? Enumerable.Empty<XElement>()).Attributes())
    {
        foreach (Match match in resourceUse.Matches(attr.Value))
        {
            var key = match.Groups[1].Value.Trim('\'', '"');
            if (!resourceDefinitions.TryGetValue(key, out var owners)) continue;
            foreach (var owner in owners)
            {
                if (owner.Equals(source, StringComparison.OrdinalIgnoreCase)) continue;
                AddEdge(xamlEdges, source, owner);
                resourceLinks++;
            }
        }
        if (attr.Name.LocalName == "ResourceKey" &&
            resourceDefinitions.TryGetValue(attr.Value, out var explicitOwners))
        {
            foreach (var owner in explicitOwners)
            {
                if (owner.Equals(source, StringComparison.OrdinalIgnoreCase)) continue;
                AddEdge(xamlEdges, source, owner);
                resourceLinks++;
            }
        }
        if (attr.Name.LocalName != "Source" || string.IsNullOrWhiteSpace(attr.Value) ||
            attr.Value.StartsWith("pack:", StringComparison.OrdinalIgnoreCase) ||
            attr.Value.StartsWith("/", StringComparison.OrdinalIgnoreCase)) continue;
        var candidate = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(full)!,
            attr.Value.Replace('/', Path.DirectorySeparatorChar)));
        if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(candidate)) continue;
        var relative = Path.GetRelativePath(root, candidate).Replace('\\', '/');
        AddEdge(xamlEdges, source, relative);
        xamlSourceLinks++;
    }
}

// Native security code is part of the shipped application. Track local
// C/C++ include relationships so changes to shared security headers expose
// their source-file impact in the same reverse-dependency report.
var nativePaths = tracked.Where(p =>
        Regex.IsMatch(p, @"\.(c|cc|cpp|cxx|h|hh|hpp|hxx)$", RegexOptions.IgnoreCase))
    .Where(p => !p.Split('/').Any(s => s is "bin" or "obj" or "archive"))
    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
var nativeEdges = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var includePattern = new Regex(@"^\s*#\s*include\s*[<""]([^""<>]+)[>""]", RegexOptions.Compiled | RegexOptions.Multiline);
foreach (var source in nativePaths)
{
    var sourceFull = Path.Combine(root, source);
    var content = await File.ReadAllTextAsync(sourceFull);
    foreach (Match match in includePattern.Matches(content))
    {
        var include = match.Groups[1].Value.Replace('\\', '/');
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFull)!, include.Replace('/', Path.DirectorySeparatorChar))),
            Path.GetFullPath(Path.Combine(root, include.Replace('/', Path.DirectorySeparatorChar))),
            Path.GetFullPath(Path.Combine(root, "sec/inc", include.Replace('/', Path.DirectorySeparatorChar))),
            Path.GetFullPath(Path.Combine(root, "sec/internal", include.Replace('/', Path.DirectorySeparatorChar)))
        };
        var targetFull = candidates.FirstOrDefault(candidate =>
            candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(candidate));
        if (targetFull is null) continue;
        var target = Path.GetRelativePath(root, targetFull).Replace('\\', '/');
        if (!target.Equals(source, StringComparison.OrdinalIgnoreCase))
            AddEdge(nativeEdges, source, target);
    }
}

var allEdges = new Dictionary<string, HashSet<string>>(edges, StringComparer.OrdinalIgnoreCase);
foreach (var (source, targets) in xamlEdges)
    foreach (var target in targets) AddEdge(allEdges, source, target);
foreach (var (source, targets) in nativeEdges)
    foreach (var target in targets) AddEdge(allEdges, source, target);
var reverse = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
foreach (var (source, targets) in allEdges)
    foreach (var target in targets)
    {
        if (!reverse.TryGetValue(target, out var sources)) reverse[target] = sources = new(StringComparer.OrdinalIgnoreCase);
        sources.Add(source);
    }


var projectFiles = tracked.Where(p =>
        p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
        p.EndsWith(".props", StringComparison.OrdinalIgnoreCase) ||
        p.EndsWith(".targets", StringComparison.OrdinalIgnoreCase) ||
        p.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase) ||
        Path.GetFileName(p).Equals("CMakeLists.txt", StringComparison.OrdinalIgnoreCase))
    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
var projectReferences = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var projectMembers = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var msbuildImports = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
var projectReferenceCount = 0;
var importCount = 0;
foreach (var projectPath in projectFiles)
{
    if (Path.GetFileName(projectPath).Equals("CMakeLists.txt", StringComparison.OrdinalIgnoreCase))
    {
        // Capture literal source/header paths in CMake source lists. Variable
        // expansion, generator expressions and globbing remain documented
        // limitations; the literal list still maps the SecEng build inputs.
        var cmakeText = await File.ReadAllTextAsync(Path.Combine(root, projectPath));
        var cmakeSource = new Regex(
            @"(?<![A-Za-z0-9_])(?:\.\.?[\\/])?[A-Za-z0-9_./\\+-]+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        foreach (Match match in cmakeSource.Matches(cmakeText))
        {
            var member = ResolveRepoPath(projectPath, match.Value);
            if (member is not null) AddEdge(projectMembers, projectPath, member);
        }
        continue;
    }

    XDocument projectXml;
    try { projectXml = XDocument.Load(Path.Combine(root, projectPath)); }
    catch { continue; }

    // Explicit source/header membership in Visual C++ projects is important
    // because native files are not covered by the managed project graph.
    foreach (var item in projectXml.Descendants().Where(e =>
                 e.Name.LocalName is "ClCompile" or "ClInclude" or "ResourceCompile" or "None"))
    {
        var includePath = item.Attribute("Include")?.Value;
        if (string.IsNullOrWhiteSpace(includePath) || includePath.Contains("$(", StringComparison.Ordinal)) continue;
        var member = ResolveRepoPath(projectPath, includePath);
        if (member is not null) AddEdge(projectMembers, projectPath, member);
    }

    foreach (var reference in projectXml.Descendants().Where(e => e.Name.LocalName == "ProjectReference"))
    {
        var include = reference.Attribute("Include")?.Value;
        if (string.IsNullOrWhiteSpace(include) || include.Contains("$(", StringComparison.Ordinal)) continue;
        var target = ResolveRepoPath(projectPath, include);
        if (target is null) continue;
        AddEdge(projectReferences, projectPath, target);
        projectReferenceCount++;
    }

    foreach (var import in projectXml.Descendants().Where(e => e.Name.LocalName == "Import"))
    {
        var include = import.Attribute("Project")?.Value;
        if (string.IsNullOrWhiteSpace(include) || include.Contains("$(", StringComparison.Ordinal) || include.Contains('*')) continue;
        var target = ResolveRepoPath(projectPath, include);
        if (target is null) continue;
        AddEdge(msbuildImports, projectPath, target);
        importCount++;
    }
}

// Add explicit project source/header membership after parsing the project files.
// Keep the reverse map in sync so project-owned native files show their owner.
foreach (var (source, targets) in projectMembers)
    foreach (var target in targets)
    {
        AddEdge(allEdges, source, target);
        if (!reverse.TryGetValue(target, out var sources))
            reverse[target] = sources = new(StringComparer.OrdinalIgnoreCase);
        sources.Add(source);
    }

foreach (var projectPath in projectFiles.Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
{
    var directory = Path.GetDirectoryName(Path.Combine(root, projectPath))!;
    foreach (var conventionalName in new[] { "Directory.Build.props", "Directory.Build.targets" })
    {
        var current = new DirectoryInfo(directory);
        while (current is not null && current.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            var candidate = Path.Combine(current.FullName, conventionalName);
            if (File.Exists(candidate))
            {
                var relative = Path.GetRelativePath(root, candidate).Replace('\\', '/');
                AddEdge(msbuildImports, projectPath, relative);
                break;
            }
            current = current.Parent;
        }
    }
}
var projectReverse = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
foreach (var (source, targets) in projectReferences)
    foreach (var target in targets)
    {
        if (!projectReverse.TryGetValue(target, out var sources))
            projectReverse[target] = sources = new(StringComparer.OrdinalIgnoreCase);
        sources.Add(source);
    }

string[] TypeFiles(ITypeSymbol? type) =>
    type is not null && declarationFiles.TryGetValue(type.OriginalDefinition, out var files)
        ? files.ToArray()
        : [];

string? TypeFile(ITypeSymbol? type) => TypeFiles(type).FirstOrDefault();
var diRegistrations = new List<object>();
var registrationMethods = new HashSet<string>(StringComparer.Ordinal)
    { "AddSingleton", "AddScoped", "AddTransient", "AddKeyedSingleton", "AddKeyedScoped", "AddKeyedTransient" };
foreach (SyntaxTree tree in syntaxTrees)
{
    var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
    var source = tree.FilePath.Replace('\\', '/');
    SyntaxNode node = await tree.GetRootAsync();
    foreach (var invocation in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
    {
        var generic = invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name as GenericNameSyntax,
            GenericNameSyntax direct => direct,
            _ => null
        };
        if (generic is null || !registrationMethods.Contains(generic.Identifier.ValueText)) continue;
        var typeArguments = generic.TypeArgumentList.Arguments;
        if (typeArguments.Count == 0) continue;
        var serviceType = model.GetTypeInfo(typeArguments[0]).Type;
        var implementationType = typeArguments.Count > 1
            ? model.GetTypeInfo(typeArguments[1]).Type
            : serviceType;
        if (serviceType is null || implementationType is null) continue;
        diRegistrations.Add(new
        {
            source_file = source,
            registration_method = generic.Identifier.ValueText,
            service_type = serviceType.ToDisplayString(),
            implementation_type = implementationType.ToDisplayString(),
            service_file = TypeFile(serviceType),
            service_files = TypeFiles(serviceType),
            implementation_file = TypeFile(implementationType),
            implementation_files = TypeFiles(implementationType),
            line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1
        });
    }
}
var appHostCompositions = new List<object>();
var appHostPath = sourcePaths.FirstOrDefault(p => p.EndsWith("/AppHost.cs", StringComparison.OrdinalIgnoreCase));
if (appHostPath is not null)
{
    var appHostTree = syntaxTrees.FirstOrDefault(t =>
        t.FilePath.Replace('\\', '/').Equals(appHostPath, StringComparison.OrdinalIgnoreCase));
    if (appHostTree is not null)
    {
        var model = compilation.GetSemanticModel(appHostTree, ignoreAccessibility: true);
        var node = await appHostTree.GetRootAsync();
        foreach (var assignment in node.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (assignment.Left is not IdentifierNameSyntax slot) continue;
            var constructed = assignment.Right.DescendantNodesAndSelf()
                .OfType<ObjectCreationExpressionSyntax>()
                .Select(creation => model.GetTypeInfo(creation).Type)
                .Where(type => type is not null)
                .Select(type => new { type = type!.ToDisplayString(), file = TypeFile(type), files = TypeFiles(type) })
                .Where(item => item.type.EndsWith("Service", StringComparison.Ordinal) ||
                               item.type.EndsWith("Svc", StringComparison.Ordinal) ||
                               item.type.EndsWith("Repository", StringComparison.Ordinal) ||
                               item.type.EndsWith("Store", StringComparison.Ordinal) ||
                               item.type.EndsWith("Coordinator", StringComparison.Ordinal) ||
                               item.type.EndsWith("Manager", StringComparison.Ordinal))
                .GroupBy(item => item.type, StringComparer.Ordinal)
                .Select(group => group.First()).ToArray();
            if (constructed.Length == 0) continue;
            appHostCompositions.Add(new
            {
                slot = slot.Identifier.ValueText,
                source_file = appHostPath,
                method = assignment.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText,
                constructed_types = constructed,
                line = assignment.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            });
        }
    }
}
var windowCatalog = new List<object>();
foreach (var path in xamlFiles)
{
    if (!xamlDocs.TryGetValue(path, out var xml) || xml.Root is null) continue;
    var rootElement = xml.Root;
    var className = rootElement.Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;
    var codeFiles = !string.IsNullOrWhiteSpace(className) && typeMap.TryGetValue(className, out var linkedFiles)
        ? linkedFiles.ToArray() : Array.Empty<string>();
    var codeFile = codeFiles.FirstOrDefault();
    var rootType = rootElement.Name.LocalName;
    if (rootType is "Window" or "Page" or "UserControl" or "NavigationWindow" ||
        path.StartsWith("app/Views/", StringComparison.OrdinalIgnoreCase))
    {
        windowCatalog.Add(new
        {
            xaml_file = path,
            xaml_class = className,
            root_element = rootType,
            code_file = codeFile,
            code_files = codeFiles,
            linked = codeFiles.Length > 0
        });
    }
}

var output = new
{
    schema_version = 3,
    generated_from_commit = Git(root, "rev-parse", "HEAD").Trim(),
    analyzer = "Roslyn C# semantic symbol binding, WPF XAML class/resource/source references, and local C/C++ include resolution",
    scope = new {
        csharp_files = sourcePaths.Length,
        xaml_files = xamlFiles.Length,
        native_files = nativePaths.Length,
        resolved_symbol_nodes = resolvedSymbols,
        csharp_files_included = "All tracked C# source files across the repository, including app/, src/, tests/, tools/, svc/, dev/ and root entry points. Historical archive snapshots and generated build output are excluded.",
        limitation = "Best-effort cross-project Roslyn binding plus local C/C++ include resolution. Unresolved external/package/WPF symbols, project-specific build constants, conditional includes and compiler include paths may prevent some bindings. Reflection, runtime DI registration, generated code, dynamic resource keys and runtime-composed paths may be absent."
    },
    csharp_symbol_dependencies = edges.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.OrderBy(v => v).ToArray()),
    xaml_dependencies = xamlEdges.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.OrderBy(v => v).ToArray()),
    native_dependencies = nativeEdges.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.OrderBy(v => v).ToArray()),
    reverse_dependents = reverse.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.ToArray()),
    xaml_metrics = new { xaml_class_links = xamlClassLinks, resource_key_links = resourceLinks, source_path_links = xamlSourceLinks },
    native_metrics = new { files = nativePaths.Length, include_edges = nativeEdges.Sum(x => x.Value.Count) },
    project_graph = new {
        project_files = projectFiles.Length,
        project_reference_count = projectReferenceCount,
        import_count = importCount,
        project_references = projectReferences.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.ToArray()),
        project_file_members = projectMembers.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.OrderBy(v => v).ToArray()),
        reverse_project_dependents = projectReverse.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.ToArray()),
        msbuild_imports = msbuildImports.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.ToArray()),
        note = "ProjectReference, explicit Visual C++ and literal CMake source/header membership, plus resolvable explicit/Directory.Build imports. SDK implicit compile globs, CMake variable expansion/generator expressions/globbing, conditions, property expansion, wildcard imports and generated build inputs are not fully evaluated."
    },
    dependency_injection = new {
        registrations = diRegistrations,
        manual_apphost_compositions = appHostCompositions,
        note = "Generic Microsoft.Extensions.DependencyInjection registrations are semantically bound. AppHost construction slots are inferred from direct object creation inside assignments; factories, reflection and registrations outside scanned C# scope may be absent."
    },
    window_catalog = windowCatalog,
    semantic_analysis = new {
        note = "The analyzer binds only type syntax, object creation, attributes and invocations to keep the repository scan bounded. Unresolved framework/project symbols are omitted."
    }
};
var outputPath = Path.Combine(docs, "FILE_SEMANTIC_DEPENDENCIES.json");
await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);

var report = new System.Text.StringBuilder();
report.AppendLine("# File Impact Report");
report.AppendLine();
report.AppendLine($"Generated from commit: `{output.generated_from_commit}`");
report.AppendLine();
report.AppendLine("This report ranks files by the number of distinct tracked source files that reference them in the current best-effort semantic graph. A high count means a change may have a wider impact; it is not a measure of file quality or proof of runtime usage.");
report.AppendLine();
report.AppendLine("## Highest-dependency files");
report.AppendLine();
report.AppendLine("| File | Direct dependents |");
report.AppendLine("|---|---:|");
foreach (var item in reverse.OrderByDescending(x => x.Value.Count).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Take(30))
    report.AppendLine($"| `{item.Key}` | {item.Value.Count} |");
report.AppendLine();
report.AppendLine("## Project and service wiring");
report.AppendLine();
report.AppendLine($"Project files: {projectFiles.Length}; project-reference edges: {projectReferenceCount}; explicit source-membership edges: {projectMembers.Sum(x => x.Value.Count)}; MSBuild import edges: {importCount}.");
report.AppendLine();
report.AppendLine($"DI registrations: {diRegistrations.Count}; AppHost composition slots: {appHostCompositions.Count}; XAML window/view entries: {windowCatalog.Count}.");
report.AppendLine();
report.AppendLine("See `project_graph`, `dependency_injection` and `window_catalog` in `FILE_SEMANTIC_DEPENDENCIES.json` for detailed links and reverse dependents.");
report.AppendLine();
report.AppendLine("## Before modifying or deleting a file");
report.AppendLine();
report.AppendLine("1. Inspect its direct dependents in `FILE_SEMANTIC_DEPENDENCIES.json` under `reverse_dependents`.");
report.AppendLine("2. Inspect its explicit path references in `FILE_DEPENDENCIES.json`.");
report.AppendLine("3. Search for reflection, dependency-injection registrations, resource keys, generated code and runtime-composed paths; these may not be represented.");
report.AppendLine("4. Build the affected projects and run their tests. Do not delete a file solely because this report shows no dependents.");
report.AppendLine();
report.AppendLine($"Scope: {sourcePaths.Length} C# files, {xamlFiles.Length} XAML files and {nativePaths.Length} native C/C++ files; {edges.Sum(x => x.Value.Count)} C# edges, {xamlEdges.Sum(x => x.Value.Count)} XAML edges and {nativeEdges.Sum(x => x.Value.Count)} native include edges.");
report.AppendLine();
report.AppendLine("The graph is best-effort. Unresolved framework or cross-project symbols, conditional native includes, compiler include paths, reflection, runtime DI, generated code, dynamic resource keys and runtime-composed paths can be absent.");
await File.WriteAllTextAsync(Path.Combine(docs, "FILE_IMPACT_REPORT.md"), report.ToString());

Console.WriteLine($"Semantic graph: {sourcePaths.Length} C# files, {xamlFiles.Length} XAML files, {nativePaths.Length} native files, {edges.Sum(x => x.Value.Count)} C# edges, {xamlEdges.Sum(x => x.Value.Count)} XAML edges, {nativeEdges.Sum(x => x.Value.Count)} native include edges; {resolvedSymbols} resolved symbol nodes.");
Console.WriteLine($"Project graph: {projectFiles.Length} project files, {projectReferenceCount} project references, {projectMembers.Sum(x => x.Value.Count)} source-membership edges, {importCount} imports; {diRegistrations.Count} DI registrations, {appHostCompositions.Count} AppHost slots, {windowCatalog.Count} windows/views.");
Console.WriteLine("Semantic analysis completed; unresolved symbols are omitted and documented in the output.");

string? ResolveRepoPath(string sourcePath, string include)
{
    var sourceDirectory = Path.GetDirectoryName(Path.Combine(root, sourcePath));
    if (sourceDirectory is null) return null;
    var candidate = Path.GetFullPath(Path.Combine(sourceDirectory, include.Replace('\\', Path.DirectorySeparatorChar)));
    if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
    if (!File.Exists(candidate)) return null;
    return Path.GetRelativePath(root, candidate).Replace('\\', '/');
}
static void AddEdge(Dictionary<string, HashSet<string>> map, string source, string target)
{
    if (!map.TryGetValue(source, out var set)) map[source] = set = new(StringComparer.OrdinalIgnoreCase);
    set.Add(target);
}
static string FindRoot()
{
    var current = new DirectoryInfo(Environment.CurrentDirectory);
    while (current is not null && !File.Exists(Path.Combine(current.FullName, "ShouTech.ERP.csproj")))
        current = current.Parent;
    return current?.FullName ?? throw new DirectoryNotFoundException("Run RepoGraph from inside the ShouTech repository.");
}
static string Git(string root, params string[] args)
{
    using var process = new System.Diagnostics.Process();
    process.StartInfo = new System.Diagnostics.ProcessStartInfo("git") {
        WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
    };
    foreach (var arg in args) process.StartInfo.ArgumentList.Add(arg);
    process.Start();
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException("git " + string.Join(" ", args) + " failed.");
    return output;
}
