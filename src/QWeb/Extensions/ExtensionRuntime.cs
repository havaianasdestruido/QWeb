using NLua;
using QWeb.Browsing;
using System;
using System.Collections.Generic;

namespace QWeb.Extensions
{
    /// <summary>One loaded Lua extension with a restricted, manifest-driven API surface.</summary>
    public sealed class ExtensionRuntime : IDisposable
    {
        readonly Lua lua;
        readonly List<ExtensionMenuAction> dynamicMenu = new List<ExtensionMenuAction>();
        bool disposed;

        public ExtensionManifest Manifest { get; private set; }
        public string SourcePath { get; private set; }
        public string Error { get; private set; }
        public bool Loaded { get; private set; }
        public IList<ExtensionMenuAction> DynamicMenuItems { get { return dynamicMenu; } }
        internal ExtensionApi Api { get; private set; }

        public ExtensionRuntime(ExtensionManifest manifest, string mainSource, string sourcePath, Func<ExtensionContext> context)
        {
            Manifest = manifest;
            SourcePath = sourcePath ?? "";
            lua = new Lua();
            Api = new ExtensionApi(manifest, context);
            try
            {
                lua["qweb_api"] = Api;
                lua["qweb_menu"] = this;
                lua.DoString(Bootstrap());
                lua.DoString(mainSource, sourcePath ?? manifest.Main);
                Loaded = true;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                BrowserLog.Write("extension", "Failed to load " + manifest.Id + ": " + ex.Message);
            }
        }

        public void Invoke(string functionName, params object[] args)
        {
            if (!Loaded || string.IsNullOrEmpty(functionName)) return;
            try
            {
                object value = lua[functionName];
                var function = value as LuaFunction;
                if (function == null) return;
                function.Call(args);
            }
            catch (Exception ex)
            {
                BrowserLog.Write("extension", "Callback " + functionName + " in " + Manifest.Id + " failed", ex);
            }
        }

        public void RegisterMenu(string title, string callback)
        {
            if (!Manifest.Has(ExtensionPermissions.ContextMenu)) return;
            dynamicMenu.Add(new ExtensionMenuAction(this, title ?? "Extension", callback ?? ""));
        }

        string Bootstrap()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("os=nil; io=nil; package=nil; dofile=nil; loadfile=nil; require=nil; debug=nil;");
            sb.AppendLine("function log(...) qweb_api:Log(table.concat({...}, ' ')) end");
            sb.AppendLine("local function __list(arr)");
            sb.AppendLine("  local out = {}");
            sb.AppendLine("  if arr then for i = 1, (tonumber(arr.Length) or 0) do out[i] = arr[i] end end");
            sb.AppendLine("  return out");
            sb.AppendLine("end");
            if (Manifest.Has(ExtensionPermissions.Page))
            {
                sb.AppendLine("page = {");
                sb.AppendLine("  url = function() return qweb_api:PageUrl() end,");
                sb.AppendLine("  title = function() return qweb_api:PageTitle() end,");
                sb.AppendLine("  text = function() return qweb_api:PageText() end,");
                sb.AppendLine("  selected_text = function() return qweb_api:SelectedText() end,");
                sb.AppendLine("  links = function() return __list(qweb_api:PageLinks()) end,");
                sb.AppendLine("  images = function() return __list(qweb_api:PageImages()) end,");
                sb.AppendLine("  context_tag = function() return qweb_api:ContextTag() end,");
                sb.AppendLine("  context_src = function() return qweb_api:ContextSrc() end,");
                sb.AppendLine("  context_href = function() return qweb_api:ContextHref() end,");
                sb.AppendLine("  context_alt = function() return qweb_api:ContextAlt() end");
                sb.AppendLine("}");
            }
            if (Manifest.Has(ExtensionPermissions.Clipboard))
                sb.AppendLine("clipboard = { set_text = function(t) qweb_api:ClipboardSetText(t) end }");
            if (Manifest.Has(ExtensionPermissions.Ui))
                sb.AppendLine("ui = { alert = function(m) qweb_api:UiAlert(m) end, confirm = function(m) return qweb_api:UiConfirm(m) end }");
            if (Manifest.Has(ExtensionPermissions.Http))
                sb.AppendLine("http = { get = function(u) return qweb_api:HttpGet(u) end, get_bytes = function(u) return qweb_api:HttpGetBytes(u) end }");
            if (Manifest.Has(ExtensionPermissions.Download))
                sb.AppendLine("download = { save_bytes = function(d, n) return qweb_api:SaveBytes(d, n) end }");
            if (Manifest.Has(ExtensionPermissions.Images))
                sb.AppendLine("images = { to_png = function(d) return qweb_api:ImagesToPng(d) end }");
            if (Manifest.Has(ExtensionPermissions.Images) && Manifest.Has(ExtensionPermissions.Download))
                sb.AppendLine("images.convert_and_save = function(u, n) return qweb_api:ImagesConvertAndSave(u, n) end");
            if (Manifest.Has(ExtensionPermissions.ContextMenu))
                sb.AppendLine("context_menu = { add = function(t, cb) qweb_menu:RegisterMenu(t, cb) end }");
            return sb.ToString();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { lua.Close(); } catch { }
        }
    }
}
