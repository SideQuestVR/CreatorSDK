namespace BS
{
    /// <summary>
    /// Which of the app's pages a world asks to show the local player (<see cref="BSScene.OpenGroup"/>,
    /// <see cref="BSScene.OpenWorld"/>, <see cref="BSScene.OpenEvent"/>; <see cref="BSSceneEvents.OnMenuPageRequested"/>).
    /// </summary>
    public enum MenuPageKind
    {
        /// <summary>A group's page, where the player can join it.</summary>
        Group,
        /// <summary>A world's page, where the player can bookmark it.</summary>
        World,
        /// <summary>An event's page, where the player can follow it.</summary>
        Event,
    }
}
