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
            sb.AppendLine("local __api = (function(native, menuNative)");
            sb.AppendLine("  local api = { log = function(...) local p = {}; for i=1,select('#', ...) do p[#p+1] = tostring(select(i, ...)) end; native:Log(table.concat(p, ' ')) end }");
            if (Manifest.Has(ExtensionPermissions.Page))
            {
                sb.AppendLine("  api.page = {");
                sb.AppendLine("    url=function() return native:PageUrl() end, title=function() return native:PageTitle() end,");
                sb.AppendLine("    text=function() return native:PageText() end, selected_text=function() return native:SelectedText() end,");
                sb.AppendLine("    links=function() return native:PageLinks() end, images=function() return native:PageImages() end,");
                sb.AppendLine("    context_tag=function() return native:ContextTag() end, context_src=function() return native:ContextSrc() end,");
                sb.AppendLine("    context_href=function() return native:ContextHref() end, context_alt=function() return native:ContextAlt() end");
                sb.AppendLine("  }");
            }
            if (Manifest.Has(ExtensionPermissions.Clipboard)) sb.AppendLine("  api.clipboard = { set_text=function(t) return native:ClipboardSetText(t) end }");
            if (Manifest.Has(ExtensionPermissions.Ui)) sb.AppendLine("  api.ui = { alert=function(m) return native:UiAlert(m) end, confirm=function(m) return native:UiConfirm(m) end }");
            if (Manifest.Has(ExtensionPermissions.Http)) sb.AppendLine("  api.http = { get=function(u) return native:HttpGet(u) end, get_bytes=function(u) return native:HttpGetBytes(u) end }");
            if (Manifest.Has(ExtensionPermissions.Download)) sb.AppendLine("  api.download = { save_bytes=function(d,n) return native:SaveBytes(d,n) end }");
            if (Manifest.Has(ExtensionPermissions.Images)) sb.AppendLine("  api.images = { to_png=function(d) return native:ImagesToPng(d) end }");
            if (Manifest.Has(ExtensionPermissions.Images) && Manifest.Has(ExtensionPermissions.Download) && Manifest.Has(ExtensionPermissions.Http)) sb.AppendLine("  api.images.convert_and_save=function(u,n) return native:ImagesConvertAndSave(u,n) end");
            if (Manifest.Has(ExtensionPermissions.ContextMenu)) sb.AppendLine("  api.context_menu = { add=function(t,cb) return menuNative:RegisterMenu(t,cb) end }");
            sb.AppendLine("  return api");
            sb.AppendLine("end)(qweb_api, qweb_menu)");
            sb.AppendLine("qweb_api=nil; qweb_menu=nil; os=nil; io=nil; package=nil; dofile=nil; loadfile=nil; load=nil; loadstring=nil; require=nil; import=nil; luanet=nil; debug=nil; getfenv=nil; setfenv=nil; collectgarbage=nil;");
            sb.AppendLine("function log(...) return __api.log(...) end");
            sb.AppendLine("api = __api; __api = nil");
            if (Manifest.Has(ExtensionPermissions.Page))
            {
                sb.AppendLine("local function __list(text) local out = {}; if type(text)=='string' then for part in (text .. '\\n'):gmatch('([^\\n]+)\\n') do out[#out+1]=part end end; return out end");
                sb.AppendLine("page = { url=api.page.url, title=api.page.title, text=api.page.text, selected_text=api.page.selected_text,");
                sb.AppendLine("  links=function() return __list(api.page.links()) end, images=function() return __list(api.page.images()) end,");
                sb.AppendLine("  context_tag=api.page.context_tag, context_src=api.page.context_src, context_href=api.page.context_href, context_alt=api.page.context_alt }");
            }
            if (Manifest.Has(ExtensionPermissions.Clipboard)) sb.AppendLine("clipboard = api.clipboard");
            if (Manifest.Has(ExtensionPermissions.Ui)) sb.AppendLine("ui = api.ui");
            if (Manifest.Has(ExtensionPermissions.Http)) sb.AppendLine("http = api.http");
            if (Manifest.Has(ExtensionPermissions.Download)) sb.AppendLine("download = api.download");
            if (Manifest.Has(ExtensionPermissions.Images)) sb.AppendLine("images = api.images");
            if (Manifest.Has(ExtensionPermissions.ContextMenu)) sb.AppendLine("context_menu = api.context_menu");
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
