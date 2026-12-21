namespace BossArenaRandomizer.Services
{
    public sealed class PresetConfiguration
    {
        public string RandoOptionsPreset { get; set; } = string.Empty;
        public string ArenaPreset { get; set; } = string.Empty;
        public string BossPreset { get; set; } = string.Empty;
        public string PairingPreset { get; set; } = string.Empty;
        public bool? ClearArenasEnabled { get; set; }
        public string ClearArenaReplacementId { get; set; } = "2822374";
        public bool RandomizeRegularEnemiesToNpcFights { get; set; }
        // Pairing rule files in Data\PairingRules (names without .json) applied on top of the pairing preset
        public List<string> PairingRules { get; set; } = new();
    }
}
