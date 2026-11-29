namespace BotTraversal
{
    // BepInEx ConfigurationManager reads these optional public fields through reflection.
    // Display metadata only: keep the original ConfigDefinition keys for saved settings.
    internal sealed class ConfigurationManagerAttributes
    {
        public string DispName;
        public int? Order;
        // RC205: shown only with ConfigurationManager's "Advanced settings" ticked (test tools and developer options)
        public bool? IsAdvanced;
    }
}
