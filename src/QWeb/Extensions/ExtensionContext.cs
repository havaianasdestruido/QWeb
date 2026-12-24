using System;
using System.Collections.Generic;

namespace QWeb.Extensions
{
    /// <summary>Snapshot of the page and right-click target handed to Lua callbacks.</summary>
    public sealed class ExtensionContext
    {
        public string Url { get; set; }
        public string Title { get; set; }
        public string PageText { get; set; }
        public string SelectedText { get; set; }
        public string ContextTag { get; set; }
        public string ContextSrc { get; set; }
        public string ContextHref { get; set; }
        public string ContextAlt { get; set; }
        public List<string> Links { get; set; }
        public List<string> Images { get; set; }

        public ExtensionContext()
        {
            Url = ""; Title = ""; PageText = ""; SelectedText = "";
            ContextTag = ""; ContextSrc = ""; ContextHref = ""; ContextAlt = "";
            Links = new List<string>(); Images = new List<string>();
        }
    }
}
