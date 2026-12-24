using NLua;
using System;
using System.Collections.Generic;
using System.Text;
using LuaState = NLua.Lua;

namespace QWeb.Lua.Duckling
{
    /// <summary>Owns Lua parsing, sandbox setup, script execution, and callback dispatch.</summary>
    public sealed class LuaExtensionInterpreter : IDisposable
    {
        readonly LuaState lua;
        readonly Action<string, Exception> logError;
        readonly Action<string, string> registerMenu;
        bool disposed;

        public bool Loaded { get; private set; }
        public string Error { get; private set; }

        public LuaExtensionInterpreter(string source, string sourcePath, IEnumerable<string> permissions,
            object api, Action<string, string> registerMenu, Action<string, Exception> logError)
        {
            this.registerMenu = registerMenu;
            this.logError = logError;
            lua = new LuaState();
            try
            {
                lua["qweb_api"] = api;
                lua["qweb_menu"] = this;
                lua.DoString(Bootstrap(permissions) + "\n" + (source ?? ""), sourcePath ?? "extension.lua");
                Loaded = true;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                if (logError != null) logError("Failed to load Lua extension: " + ex.Message, ex);
            }
        }

        public void Invoke(string functionName, params object[] args)
        {
            if (!Loaded || string.IsNullOrEmpty(functionName)) return;
            try
            {
                var function = lua[functionName] as LuaFunction;
                if (function != null) function.Call(args);
            }
            catch (Exception ex)
            {
                if (logError != null) logError("Lua callback " + functionName + " failed", ex);
            }
        }

        public void RegisterMenu(string title, string callback)
        {
            if (registerMenu != null) registerMenu(title, callback);
        }

        static string Bootstrap(IEnumerable<string> declared)
        {
            var permissions = new HashSet<string>(declared ?? new string[0], StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine("local __api = (function(native, menuNative)");
            sb.AppendLine("  local api = { log = function(...) local p = {}; for i=1,select('#', ...) do p[#p+1] = tostring(select(i, ...)) end; native:Log(table.concat(p, ' ')) end }");
            if (permissions.Contains("page"))
            {
                sb.AppendLine("  api.page = {");
                sb.AppendLine("    url=function() return native:PageUrl() end, title=function() return native:PageTitle() end,");
                sb.AppendLine("    text=function() return native:PageText() end, selected_text=function() return native:SelectedText() end,");
                sb.AppendLine("    links=function() return native:PageLinks() end, images=function() return native:PageImages() end,");
                sb.AppendLine("    context_tag=function() return native:ContextTag() end, context_src=function() return native:ContextSrc() end,");
                sb.AppendLine("    context_href=function() return native:ContextHref() end, context_alt=function() return native:ContextAlt() end");
                sb.AppendLine("  }");
            }
            if (permissions.Contains("clipboard")) sb.AppendLine("  api.clipboard = { set_text=function(t) return native:ClipboardSetText(t) end }");
            if (permissions.Contains("ui")) sb.AppendLine("  api.ui = { alert=function(m) return native:UiAlert(m) end, confirm=function(m) return native:UiConfirm(m) end }");
            if (permissions.Contains("http")) sb.AppendLine("  api.http = { get=function(u) return native:HttpGet(u) end, get_bytes=function(u) return native:HttpGetBytes(u) end }");
            if (permissions.Contains("download")) sb.AppendLine("  api.download = { save_bytes=function(d,n) return native:SaveBytes(d,n) end }");
            if (permissions.Contains("images")) sb.AppendLine("  api.images = { to_png=function(d) return native:ImagesToPng(d) end }");
            if (permissions.Contains("contextMenu")) sb.AppendLine("  api.context_menu = { add=function(t,cb) return menuNative:RegisterMenu(t,cb) end }");
            sb.AppendLine("  return api");
            sb.AppendLine("end)(qweb_api, qweb_menu)");
            sb.AppendLine("qweb_api=nil; qweb_menu=nil; os=nil; io=nil; package=nil; dofile=nil; loadfile=nil; load=nil; loadstring=nil; require=nil; import=nil; luanet=nil; debug=nil; getfenv=nil; setfenv=nil; collectgarbage=nil;");
            sb.AppendLine("function log(...) return __api.log(...) end");
            sb.AppendLine("api = __api; __api = nil");
            if (permissions.Contains("page"))
            {
                sb.AppendLine("local function __list(text) local out = {}; if type(text)=='string' then for part in (text .. '\\n'):gmatch('([^\\n]+)\\n') do out[#out+1]=part end end; return out end");
                sb.AppendLine("page = { url=api.page.url, title=api.page.title, text=api.page.text, selected_text=api.page.selected_text,");
                sb.AppendLine("  links=function() return __list(api.page.links()) end, images=function() return __list(api.page.images()) end,");
                sb.AppendLine("  context_tag=api.page.context_tag, context_src=api.page.context_src, context_href=api.page.context_href, context_alt=api.page.context_alt }");
            }
            if (permissions.Contains("clipboard")) sb.AppendLine("clipboard = api.clipboard");
            if (permissions.Contains("ui")) sb.AppendLine("ui = api.ui");
            if (permissions.Contains("http")) sb.AppendLine("http = api.http");
            if (permissions.Contains("download")) sb.AppendLine("download = api.download");
            if (permissions.Contains("images")) sb.AppendLine("images = api.images");
            if (permissions.Contains("contextMenu")) sb.AppendLine("context_menu = api.context_menu");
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
