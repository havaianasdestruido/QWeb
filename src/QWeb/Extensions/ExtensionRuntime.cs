using QWeb.Browsing;
using QWeb.Lua.Duckling;
using System;
using System.Collections.Generic;

namespace QWeb.Extensions
{
    /// <summary>Browser-side extension permissions and API bridge for the Lua Duckling.</summary>
    public sealed class ExtensionRuntime : IDisposable
    {
        readonly List<ExtensionMenuAction> dynamicMenu = new List<ExtensionMenuAction>();
        readonly LuaExtensionInterpreter interpreter;
        bool disposed;

        public ExtensionManifest Manifest { get; private set; }
        public string SourcePath { get; private set; }
        public string Error { get { return interpreter.Error; } }
        public bool Loaded { get { return interpreter.Loaded; } }
        public IList<ExtensionMenuAction> DynamicMenuItems { get { return dynamicMenu; } }
        internal ExtensionApi Api { get; private set; }

        public ExtensionRuntime(ExtensionManifest manifest, string mainSource, string sourcePath, Func<ExtensionContext> context)
        {
            Manifest = manifest;
            SourcePath = sourcePath ?? "";
            Api = new ExtensionApi(manifest, context);
            interpreter = new LuaExtensionInterpreter(mainSource, sourcePath ?? manifest.Main,
                manifest.DeclaredPermissions, Api, RegisterMenu, LogInterpreterError);
        }

        void LogInterpreterError(string message, Exception exception)
        {
            BrowserLog.Write("extension", Manifest.Id + ": " + message, exception);
        }

        public void Invoke(string functionName, params object[] args)
        {
            if (disposed) return;
            interpreter.Invoke(functionName, args);
        }

        void RegisterMenu(string title, string callback)
        {
            if (!Manifest.Has(ExtensionPermissions.ContextMenu)) return;
            dynamicMenu.Add(new ExtensionMenuAction(this, title ?? "Extension", callback ?? ""));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            interpreter.Dispose();
        }
    }
}
