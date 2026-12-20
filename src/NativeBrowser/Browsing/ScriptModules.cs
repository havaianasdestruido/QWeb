using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jint;
using Jint.Runtime.Modules;

namespace NativeBrowser.Browsing
{
    sealed class ScriptModules : AsyncModuleLoader
    {
        readonly Uri baseUri;
        readonly Dictionary<string, string> sources = new Dictionary<string, string>();

        public ScriptModules(Uri baseUri) { this.baseUri = baseUri; }

        public void Add(string url, string source) { sources[url] = source; }

        public override ResolvedSpecifier Resolve(string referencingModuleLocation, ModuleRequest request)
        {
            string specifier = request.Specifier;
            Uri absolute;
            if (!Uri.TryCreate(specifier, UriKind.Absolute, out absolute))
            {
                if (!specifier.StartsWith("./") && !specifier.StartsWith("../") && !specifier.StartsWith("/"))
                    throw new InvalidOperationException("Bare module specifiers require an import map.");
                absolute = new Uri(referencingModuleLocation == null ? baseUri : new Uri(referencingModuleLocation), specifier);
            }
            return new ResolvedSpecifier(request, absolute.AbsoluteUri, absolute, SpecifierType.RelativeOrAbsolute);
        }

        protected override async Task<string> LoadModuleContentsAsync(Engine engine, ResolvedSpecifier resolved, CancellationToken ct)
        {
            string source;
            if (sources.TryGetValue(resolved.Key, out source)) return source;
            Uri uri = resolved.Uri;
            if (uri.Scheme != "http" && uri.Scheme != "https" && uri.Scheme != "file" && uri.Scheme != "data")
                throw new NotSupportedException("Unsupported module URL.");
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                linked.CancelAfter(15000);
                FetchResult result = await Fetcher.FetchAsync(new NavRequest { Uri = uri, Referrer = baseUri }, linked.Token);
                if (result.Status >= 400) throw new InvalidOperationException("Module request failed.");
                return Fetcher.Decode(result.Data, result.Charset);
            }
        }
    }
}
