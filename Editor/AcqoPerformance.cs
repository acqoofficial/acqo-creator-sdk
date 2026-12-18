namespace Acqo.Creator.Editor
{
    public enum AcqoPerformanceRank
    {
        Excellent,
        Good,
        Medium,
        Poor,
        VeryPoor
    }

    // Starting thresholds, to be tuned by profiling on the lowest supported phone.
    // The ceiling of Poor equals the hard validator limit; Very Poor cannot upload.
    public static class AcqoPerformance
    {
        private readonly struct Tier
        {
            public readonly long Triangles, TextureBytes;
            public readonly int Materials, Bones, Lights;

            public Tier(long triangles, int materials, long textureMb, int bones, int lights)
            {
                Triangles = triangles;
                Materials = materials;
                TextureBytes = textureMb * 1_000_000;
                Bones = bones;
                Lights = lights;
            }
        }

        // Excellent, Good, Medium, Poor.
        private static readonly Tier[] ItemTiers =
        {
            new(5_000, 2, 25, 150, 0), new(10_000, 4, 50, 300, 0),
            new(15_000, 6, 75, 600, 0), new(AcqoValidator.ItemTriangleLimit, 8, 100, AcqoValidator.ItemRigBoneLimit, 0)
        };

        private static readonly Tier[] WorldTiers =
        {
            new(150_000, 50, 50, int.MaxValue, 2), new(300_000, 100, 100, int.MaxValue, 4),
            new(500_000, 150, 150, int.MaxValue, 6), new(AcqoValidator.WorldTriangleLimit, 250, 200, int.MaxValue, 8)
        };

        public static AcqoPerformanceRank Rate(AcqoValidationReport report)
        {
            if (report == null)
                return AcqoPerformanceRank.VeryPoor;
            if (report.Kind == AcqoContentKind.Emote)
                return AcqoPerformanceRank.Excellent;

            Tier[] tiers = report.Kind == AcqoContentKind.World ? WorldTiers : ItemTiers;
            for (int index = 0; index < tiers.Length; index++)
            {
                Tier tier = tiers[index];
                if (report.Triangles <= tier.Triangles && report.Materials <= tier.Materials &&
                    report.TextureSourceBytes <= tier.TextureBytes && report.RigBones <= tier.Bones &&
                    (report.Kind != AcqoContentKind.World || report.Lights <= tier.Lights))
                    return (AcqoPerformanceRank)index;
            }

            return AcqoPerformanceRank.VeryPoor;
        }

        public static string Label(AcqoPerformanceRank rank) => rank switch
        {
            AcqoPerformanceRank.Excellent => "Excellent",
            AcqoPerformanceRank.Good => "Good",
            AcqoPerformanceRank.Medium => "Medium",
            AcqoPerformanceRank.Poor => "Poor (may be hidden on mobile)",
            _ => "Very Poor (cannot upload)"
        };
    }
}
