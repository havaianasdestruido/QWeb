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
                lua.DoString(Bootstrap() + "\n" + mainSource, sourcePath ?? manifest.Main);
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
            sb.AppendLine("local api = qweb_api; qweb_api = nil");
            sb.AppendLine("local menu = qweb_menu; qweb_menu = nil");
            sb.AppendLine("os=nil; io=nil; package=nil; dofile=nil; loadfile=nil; require=nil; debug=nil;");
            sb.AppendLine("function log(...) api:Log(table.concat({...}, ' ')) end");
            sb.AppendLine("local function __list(text)");
            sb.AppendLine("  local out = {}");
            sb.AppendLine("  if type(text) == 'string' then for part in (text .. '\\n'):gmatch('([^\\n]+)\\n') do out[#out + 1] = part end end");
            sb.AppendLine("  return out");
            sb.AppendLine("end");
            if (Manifest.Has(ExtensionPermissions.Page))
            {
                sb.AppendLine("page = {");
                sb.AppendLine("  url = function() return api:PageUrl() end,");
                sb.AppendLine("  title = function() return api:PageTitle() end,");
                sb.AppendLine("  text = function() return api:PageText() end,");
                sb.AppendLine("  selected_text = function() return api:SelectedText() end,");
                sb.AppendLine("  links = function() return __list(api:PageLinks()) end,");
                sb.AppendLine("  images = function() return __list(api:PageImages()) end,");
                sb.AppendLine("  context_tag = function() return api:ContextTag() end,");
                sb.AppendLine("  context_src = function() return api:ContextSrc() end,");
                sb.AppendLine("  context_href = function() return api:ContextHref() end,");
                sb.AppendLine("  context_alt = function() return api:ContextAlt() end");
                sb.AppendLine("}");
            }
            if (Manifest.Has(ExtensionPermissions.Clipboard))
                sb.AppendLine("clipboard = { set_text = function(t) api:ClipboardSetText(t) end }");
            if (Manifest.Has(ExtensionPermissions.Ui))
                sb.AppendLine("ui = { alert = function(m) api:UiAlert(m) end, confirm = function(m) return api:UiConfirm(m) end }");
            if (Manifest.Has(ExtensionPermissions.Http))
                sb.AppendLine("http = { get = function(u) return api:HttpGet(u) end, get_bytes = function(u) return api:HttpGetBytes(u) end }");
            if (Manifest.Has(ExtensionPermissions.Download))
                sb.AppendLine("download = { save_bytes = function(d, n) return api:SaveBytes(d, n) end }");
            if (Manifest.Has(ExtensionPermissions.Images))
                sb.AppendLine("images = { to_png = function(d) return api:ImagesToPng(d) end }");
            if (Manifest.Has(ExtensionPermissions.Images) && Manifest.Has(ExtensionPermissions.Download))
                sb.AppendLine("images.convert_and_save = function(u, n) return api:ImagesConvertAndSave(u, n) end");
            if (Manifest.Has(ExtensionPermissions.ContextMenu))
                sb.AppendLine("context_menu = { add = function(t, cb) menu:RegisterMenu(t, cb) end }");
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
