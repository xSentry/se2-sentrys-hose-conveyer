using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Reflection;
using Keen.Game2.Simulation.Scripting;
using Keen.VRage.Scripting.Compilation;
using Keen.VRage.Scripting;
using System.IO;
AppDomain.CurrentDomain.AssemblyResolve += (_,e)=>{var path=Path.Combine(args[0],new AssemblyName(e.Name).Name+".dll");return File.Exists(path)?Assembly.LoadFrom(path):null;};
await Run();
async Task Run(){
Type[] game=[typeof(Keen.VRage.Core.Render.MeshBuilder),typeof(Keen.VRage.Library.Utils.StringId),typeof(Keen.VRage.DCS.Components.Entity),typeof(Keen.VRage.Core.Game.Data.Blob),typeof(Keen.Game2.Simulation.UpdateTime),typeof(Keen.Game2.Client.Input.InputGameComponent),typeof(Keen.VRage.Physics.IPhysics),typeof(Keen.VRage.Multiplayer.ClientId)];
GameWhitelistProvider<ModWhitelistProvider>.AllowedAssemblies=[typeof(int),typeof(Enumerable),typeof(System.Collections.Immutable.ImmutableArray),..game];
GameCompilationDescriptor.MetaDatas=[..game,typeof(System.Text.Json.JsonTokenType),typeof(System.Collections.Concurrent.ConcurrentDictionary<,>),typeof(System.Dynamic.DynamicObject)];
var c=new ScriptCompiler();
var desc=new ModCompilationDescriptor();
desc.SetAssemblyBundle(new Keen.VRage.Library.Reflection.BundleInfo("Sentry's Hose Conveyer",new Version(0,0,0,0)));
var scripts=Directory.GetFiles(args[1],"*.cs",SearchOption.AllDirectories).Select(f=>new Script(Path.GetFileName(f),File.ReadAllText(f))).ToArray();
var trees=(IEnumerable<CSharpSyntaxTree>)typeof(ScriptCompiler).GetMethod("ParseSyntaxTrees",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,new object[]{scripts,desc});
var comp=CSharpCompilation.Create("Sentry's Hose Conveyer.Simulation",trees,desc.MetadataReferences,desc.CompilationOptions);
var a=desc.GetAnalyzers(comp);
CSharpGeneratorDriver.Create(a.SourceGenerators,a.AnalyzerOptions?.AdditionalFiles,desc.ParseOptions,a.AnalyzerOptions?.AnalyzerConfigOptionsProvider).RunGeneratorsAndUpdateCompilation(comp,out var output,out var gd);
foreach(var diag in gd.Concat(await output.WithAnalyzers(a.Analyzers,a.AnalyzerOptions).GetAllDiagnosticsAsync()).Where(d=>d.Severity==Microsoft.CodeAnalysis.DiagnosticSeverity.Error||d.Id=="AD0001")){Console.WriteLine(diag);Environment.ExitCode=1;}
}
