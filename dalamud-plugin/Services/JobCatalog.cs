using System.Numerics;

namespace StaticCompanion.Services;

public enum JobRole
{
    Unknown,
    Tank,
    Healer,
    Melee,
    Ranged,
    Caster,
    Crafter,
    Gatherer,
}

public sealed record JobMetadata(uint Id, string Abbreviation, string Name, JobRole Role, uint IconId);

public static class JobCatalog
{
    public static readonly IReadOnlyDictionary<string, string> WindowCommands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["dutyfinder"] = "/dutyfinder",
        ["character"] = "/character",
        ["inventory"] = "/inventory",
        ["armoury"] = "/armoury",
        ["map"] = "/map",
        ["partyfinder"] = "/partyfinder",
        ["journal"] = "/journal",
        ["craftinglog"] = "/craftinglog",
        ["gatheringlog"] = "/gatheringlog",
        ["timers"] = "/timers",
        ["teleport"] = "/teleport",
        ["macros"] = "/macros",
        ["friends"] = "/friendlist",
        ["fc"] = "/freecompany",
        ["retainers"] = "/retainerlist",
    };

    public static readonly IReadOnlyList<JobMetadata> Jobs =
    [
        // Tanks
        new(19, "PLD", "Paladin", JobRole.Tank, 62119),
        new(21, "WAR", "Warrior", JobRole.Tank, 62121),
        new(32, "DRK", "Dark Knight", JobRole.Tank, 62132),
        new(37, "GNB", "Gunbreaker", JobRole.Tank, 62137),

        // Healers
        new(24, "WHM", "White Mage", JobRole.Healer, 62124),
        new(28, "SCH", "Scholar", JobRole.Healer, 62128),
        new(33, "AST", "Astrologian", JobRole.Healer, 62133),
        new(40, "SGE", "Sage", JobRole.Healer, 62140),

        // Melee DPS
        new(20, "MNK", "Monk", JobRole.Melee, 62120),
        new(22, "DRG", "Dragoon", JobRole.Melee, 62122),
        new(30, "NIN", "Ninja", JobRole.Melee, 62130),
        new(34, "SAM", "Samurai", JobRole.Melee, 62134),
        new(39, "RPR", "Reaper", JobRole.Melee, 62139),
        new(41, "VPR", "Viper", JobRole.Melee, 62141),

        // Physical Ranged DPS
        new(23, "BRD", "Bard", JobRole.Ranged, 62123),
        new(31, "MCH", "Machinist", JobRole.Ranged, 62131),
        new(38, "DNC", "Dancer", JobRole.Ranged, 62138),

        // Magical Ranged DPS
        new(25, "BLM", "Black Mage", JobRole.Caster, 62125),
        new(27, "SMN", "Summoner", JobRole.Caster, 62127),
        new(35, "RDM", "Red Mage", JobRole.Caster, 62135),
        new(42, "PCT", "Pictomancer", JobRole.Caster, 62142),
        new(36, "BLU", "Blue Mage", JobRole.Caster, 62136),

        // Crafters
        new(8, "CRP", "Carpenter", JobRole.Crafter, 62108),
        new(9, "BSM", "Blacksmith", JobRole.Crafter, 62109),
        new(10, "ARM", "Armorer", JobRole.Crafter, 62110),
        new(11, "GSM", "Goldsmith", JobRole.Crafter, 62111),
        new(12, "LTW", "Leatherworker", JobRole.Crafter, 62112),
        new(13, "WVR", "Weaver", JobRole.Crafter, 62113),
        new(14, "ALC", "Alchemist", JobRole.Crafter, 62114),
        new(15, "CUL", "Culinarian", JobRole.Crafter, 62115),

        // Gatherers
        new(16, "MIN", "Miner", JobRole.Gatherer, 62116),
        new(17, "BTN", "Botanist", JobRole.Gatherer, 62117),
        new(18, "FSH", "Fisher", JobRole.Gatherer, 62118),
    ];

    public static JobRole GetRoleFromClassJobId(uint classJobId)
    {
        var match = Jobs.FirstOrDefault(j => j.Id == classJobId);
        if (match != null) return match.Role;

        return classJobId switch
        {
            1 or 3 => JobRole.Tank,       // GLA, MRD
            6 => JobRole.Healer,          // CNJ
            2 or 4 or 29 => JobRole.Melee,// PGL, LNC, ROG
            5 => JobRole.Ranged,          // ARC
            7 or 26 => JobRole.Caster,    // THM, ACN
            _ => JobRole.Unknown,
        };
    }

    public static uint GetIconId(uint classJobId)
    {
        if (classJobId == 0) return 0;
        return 62100 + classJobId;
    }

    public static Vector4 GetRoleColor(JobRole role) => role switch
    {
        JobRole.Tank => new Vector4(0.29f, 0.56f, 0.89f, 1.0f),      // #4A90E2
        JobRole.Healer => new Vector4(0.26f, 0.71f, 0.51f, 1.0f),    // #43B581
        JobRole.Melee or JobRole.Ranged or JobRole.Caster => new Vector4(0.91f, 0.30f, 0.24f, 1.0f), // #E74C3C
        JobRole.Crafter or JobRole.Gatherer => new Vector4(0.75f, 0.62f, 0.35f, 1.0f),
        _ => new Vector4(0.70f, 0.74f, 0.80f, 1.0f),
    };
}
