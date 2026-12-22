using Jint;
using Jint.Runtime;
using Jint.Runtime.Modules;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QWeb.JS.Duckling
{
    /// <summary>Jint-backed JavaScript execution and module loading for QWeb.</summary>
    public sealed class JavaScriptEngine : IDisposable
    {
        readonly Engine engine;
        readonly BrowserModuleLoader modules;

        public JavaScriptEngine(Uri baseUri, Func<Uri, CancellationToken, Task<string>> loadModule)
        {
            if (baseUri == null) throw new ArgumentNullException(nameof(baseUri));
            if (loadModule == null) throw new ArgumentNullException(nameof(loadModule));
            modules = new BrowserModuleLoader(baseUri, loadModule);
            engine = new Engine(options =>
            {
                options.TimeoutInterval(TimeSpan.FromSeconds(2));
                options.EnableModules(modules);
            });
        }

        public void SetValue(string name, object value) { engine.SetValue(name, value); }
        public void Execute(string source) { engine.Execute(source); }
        public void Invoke(string name, params object[] arguments) { engine.Invoke(name, arguments); }
        public bool InvokeBoolean(string name, params object[] arguments) { return engine.Invoke(name, arguments).AsBoolean(); }
        public void ProcessTasks() { engine.Advanced.ProcessTasks(); }
        public ModuleImport StartImport(string url) { return new ModuleImport(engine.Modules.StartImport(url)); }
        public void AddModule(string url, string source) { modules.Add(url, source); }
        public void Dispose() { engine.Dispose(); }

        public static string JavaScriptError(Exception exception)
        {
            var javascript = exception as JavaScriptException;
            return javascript == null ? null : javascript.GetJavaScriptErrorString();
        }

        public sealed class ModuleImport
        {
            readonly ModuleImportOperation operation;
            internal ModuleImport(ModuleImportOperation operation) { this.operation = operation; }
            public bool IsCompleted { get { return operation.IsCompleted; } }
            public void GetResult() { operation.GetResult(); }
        }

        sealed class BrowserModuleLoader : AsyncModuleLoader
        {
            readonly Uri baseUri;
            readonly Func<Uri, CancellationToken, Task<string>> load;
            readonly Dictionary<string, string> sources = new Dictionary<string, string>();

            public BrowserModuleLoader(Uri baseUri, Func<Uri, CancellationToken, Task<string>> load)
            {
                this.baseUri = baseUri;
                this.load = load;
            }

            public void Add(string url, string source) { sources[url] = source; }

            public override ResolvedSpecifier Resolve(string referencingModuleLocation, ModuleRequest request)
            {
                Uri absolute;
                if (!Uri.TryCreate(request.Specifier, UriKind.Absolute, out absolute))
                {
                    string specifier = request.Specifier;
                    if (!specifier.StartsWith("./") && !specifier.StartsWith("../") && !specifier.StartsWith("/"))
                        throw new InvalidOperationException("Bare module specifiers require an import map.");
                    Uri parent = referencingModuleLocation == null ? baseUri : new Uri(referencingModuleLocation);
                    absolute = new Uri(parent, specifier);
                }
                return new ResolvedSpecifier(request, absolute.AbsoluteUri, absolute, SpecifierType.RelativeOrAbsolute);
            }

            protected override Task<string> LoadModuleContentsAsync(Engine engine, ResolvedSpecifier resolved, CancellationToken ct)
            {
                string source;
                if (sources.TryGetValue(resolved.Key, out source)) return Task.FromResult(source);
                return load(resolved.Uri, ct);
            }
        }
    }
}
