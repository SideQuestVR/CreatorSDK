namespace BS.LocalMultiplayer.Avatars
{
    /// <summary>
    /// The orb's standing proportions: the eye at FlexaBody's standing height and the hip 0.65 m below it. Where a
    /// player whose pose carries no hip is drawn, and where an orb's head rests.
    /// </summary>
    public static class OrbHipModel
    {
        /// <summary>Eye to hip, standing.</summary>
        public const float HeadToHip = 0.65f;

        /// <summary>The standing eye height: FlexaBody's (TruePoseData.StandHeightAbsolute).</summary>
        public const float StandingEyeHeight = 1.6f;

        /// <summary>The hip's height above the feet, standing.</summary>
        public const float StandingHipHeight = StandingEyeHeight - HeadToHip;
    }
}
