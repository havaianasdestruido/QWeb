namespace QWeb.Extensions
{
    /// <summary>A right-click menu item declared in a manifest or added by Lua.</summary>
    public sealed class ExtensionMenuAction
    {
        public ExtensionRuntime Runtime { get; private set; }
        public string Title { get; private set; }
        public string Callback { get; private set; }

        public ExtensionMenuAction(ExtensionRuntime runtime, string title, string callback)
        {
            Runtime = runtime;
            Title = title;
            Callback = callback;
        }

        public void Run()
        {
            Runtime.Invoke(Callback);
        }
    }
}
