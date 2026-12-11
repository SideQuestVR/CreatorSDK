using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The world's settings from altvr.app against what the world's own page and BS Settings do (Settings & Anti-cheat
    /// in the docs): "Scripts may change physics: Any script" keeps the world's own choices, the other choices don't, a
    /// page's SetSettings counts only what it changed, and zones, components and signed changes lie over all of it.
    /// </summary>
    public class WorldSiteSettingsTests
    {
        BSSceneSettings _settings;

        [SetUp]
        public void SetUp() => _settings = new BSSceneSettings("world-site-settings-test");

        [TearDown]
        public void TearDown()
        {
            if (_settings?.parentTransform != null) Object.DestroyImmediate(_settings.parentTransform.gameObject);
        }

        static Dictionary<string, object> Site(params (string key, object value)[] values)
        {
            var site = new Dictionary<string, object>();
            foreach (var (key, value) in values) site[key] = value;
            return site;
        }

        [Test]
        public void AWorldWithoutSiteSettingsKeepsEveryFreedom()
        {
            Assert.That(_settings.IsSiteControlled, Is.False);
            Assert.That(_settings.ScriptsMayChangePhysics, Is.True);
            Assert.That(_settings.SignedChangesAllowed, Is.False);
            Assert.That(float.IsNaN(_settings.PhysicsGravity), "gravity is the world's own");
            Assert.That(_settings.AllowScriptTeleport, Is.True);
        }

        [Test]
        public void SavedSettingsWithoutAChoiceAreAnyScript()
        {
            _settings.ApplySite(Site(("enable_run", false)));
            Assert.That(_settings.IsSiteControlled, Is.True);
            Assert.That(_settings.ScriptPhysics, Is.EqualTo(BSSiteSettings.ScriptPhysicsAny));
            Assert.That(_settings.ScriptsMayChangePhysics, Is.True);
            Assert.That(_settings.SignedChangesAllowed, Is.True);
        }

        [Test]
        public void AnyScriptKeepsWhatThePageChoseBeforeTheJoin()
        {
            Assert.That(_settings.PageChanged(SettingsMap.EnableNametags, "0"), Is.True);
            _settings.EnableNametags = false;
            Assert.That(_settings.PageChanged(SettingsMap.PhysicsJumpStrength, "2.5"), Is.True);
            _settings.PhysicsJumpStrength = 2.5f;
            Assert.That(_settings.PageChanged(SettingsMap.VoiceDistanceMultiplier, "1"), Is.False, "sent at its default: not chosen");

            _settings.ApplySite(Site(("script_physics", "any"), ("voice_distance_multiplier", 2d), ("physics_jump_strength", 3d)));

            Assert.That(_settings.ScriptsMayChangePhysics, Is.True);
            Assert.That(_settings.EnableNametags, Is.False, "the page's own choice stands");
            Assert.That(_settings.PhysicsJumpStrength, Is.EqualTo(2.5f), "the page's own choice stands over the site's");
            Assert.That(_settings.VoiceDistanceMultiplier, Is.EqualTo(2f), "one the page left alone takes the site's value");
        }

        [Test]
        public void NeverTheSiteWins()
        {
            _settings.PageChanged(SettingsMap.EnableNametags, "0");
            _settings.EnableNametags = false;
            _settings.ApplySite(Site(("script_physics", "off")));
            Assert.That(_settings.ScriptsMayChangePhysics, Is.False);
            Assert.That(_settings.EnableNametags, Is.True);
            Assert.That(_settings.SignedChangesAllowed, Is.False);

            _settings.ApplySite(Site(("script_physics", "signed"), ("allow_script_teleport", false)));
            Assert.That(_settings.SignedChangesAllowed, Is.True);
            Assert.That(_settings.ScriptsMayChangePhysics, Is.False);
            Assert.That(_settings.AllowScriptTeleport, Is.False);
        }

        [Test]
        public void SetSettingsCountsOnlyWhatChanged()
        {
            Assert.That(_settings.PageChanged(SettingsMap.EnableTeleport, "1"), Is.False, "the default, the first time");
            Assert.That(_settings.PageChanged(SettingsMap.EnableTeleport, "0"), Is.True);
            Assert.That(_settings.PageChanged(SettingsMap.EnableTeleport, "0"), Is.False, "the same again");
            Assert.That(_settings.PageChanged(SettingsMap.EnableTeleport, "1"), Is.True, "back on");
            Assert.That(_settings.PageChanged(SettingsMap.EnableTeleport, "1", named: true), Is.True, "SetSomeSettings means it");
            Assert.That(_settings.PageChanged(SettingsMap.ClippingPlane, "x|0.02|1500"), Is.False);
            Assert.That(_settings.PageChanged(SettingsMap.ClippingPlane, "x|0.1|1500"), Is.True);
        }

        [Test]
        public void AValueALockKeptOutIsNotTheWorlds()
        {
            _settings.IsSettingsLocked = true;
            _settings.PageChanged(SettingsMap.EnableNametags, "0");
            _settings.ApplySite(Site(("script_physics", "any"), ("enable_nametags", false)));
            Assert.That(_settings.EnableNametags, Is.False, "the site's");
            _settings.ApplySite(Site(("script_physics", "any")));
            Assert.That(_settings.EnableNametags, Is.True, "the site's default, not a page value the lock refused");
        }

        [Test]
        public void PortalsComeFromTheSite()
        {
            Assert.That(_settings.EnablePortals, Is.True);
            _settings.PageChanged(SettingsMap.EnablePortals, "1");
            _settings.ApplySite(Site(("enable_portals", false)));
            Assert.That(_settings.EnablePortals, Is.False);
            Assert.That(_settings.PageChanged(SettingsMap.EnablePortals, "1", named: true), Is.True);
            Assert.That(BSSiteSettings.Owns(SettingsMap.EnablePortals), "a page can't turn them back on without Any script");
        }

        [Test]
        public void CustomAvatarsAndTheirScriptsComeFromTheSite()
        {
            Assert.That(_settings.CustomAvatarsAllowed, Is.True);
            Assert.That(_settings.CustomAvatarScriptingAllowed, Is.False);
            _settings.IsCustomAvatarScriptingLocked = true; // the world's own latch, as it loaded
            _settings.ApplySite(Site(("script_physics", "off"), ("allow_custom_avatars", false), ("allow_custom_avatar_scripting", true)));
            Assert.That(_settings.CustomAvatarsAllowed, Is.False);
            Assert.That(_settings.CustomAvatarScriptingAllowed, Is.True);
            Assert.That(_settings.IsCustomAvatarScriptingLocked, Is.False, "the owner's choice, past the world's latch");
            _settings.ApplySite(Site(("script_physics", "off")));
            Assert.That(_settings.CustomAvatarsAllowed, Is.True, "the defaults");
            Assert.That(_settings.CustomAvatarScriptingAllowed, Is.False);
            Assert.That(BSSiteSettings.Owns(SettingsMap.CustomAvatarScriptingLocked), "a page's lock is kept out too");
            Assert.That(BSSiteSettings.Owns("isCustomAvatarsLocked"), "and a BS Settings component's");
        }

        [Test]
        public void AnyScriptKeepsTheWorldsOwnCustomAvatarLock()
        {
            _settings.IsSettingsLocked = true; // the latches are not under it
            Assert.That(_settings.PageChanged(SettingsMap.CustomAvatarScriptingLocked, "0"), Is.False, "sent at its default");
            Assert.That(_settings.PageChanged(SettingsMap.CustomAvatarsLocked, "1"), Is.True);
            _settings.IsCustomAvatarsLocked = true;
            _settings.ApplySite(Site(("script_physics", "any"), ("allow_custom_avatars", true)));
            Assert.That(_settings.IsCustomAvatarsLocked, Is.True, "the world locked them itself");
        }

        [Test]
        public void FreeFallDragComesFromTheSite()
        {
            _settings.ApplySite(Site(("physics_free_fall_angular_drag", 2d)));
            Assert.That(_settings.PhysicsFreeFallAngularDrag, Is.EqualTo(2f));
            _settings.ApplySite(Site(("physics_free_fall_angular_drag", -1d)));
            Assert.That(_settings.PhysicsFreeFallAngularDrag, Is.EqualTo(BSSceneSettings.Defaults.PhysicsFreeFallAngularDrag), "out of range is the default");
            Assert.That(BSSiteSettings.SiteKey("physicsFreeFallAngularDrag"), Is.EqualTo("physics_free_fall_angular_drag"), "a BS Settings property, by case");
        }

        [Test]
        public void GravityOnlyWhenTheSiteHasOne()
        {
            _settings.ApplySite(Site(("script_physics", "off")));
            Assert.That(float.IsNaN(_settings.PhysicsGravity));
            _settings.ApplySite(Site(("physics_gravity", 1.6d)));
            Assert.That(_settings.PhysicsGravity, Is.EqualTo(1.6f).Within(1e-6f));
            _settings.ApplySite(Site(("physics_gravity", 101d)));
            Assert.That(_settings.PhysicsGravity, Is.EqualTo(9.8f).Within(1e-6f), "out of range is the default");
        }

        [Test]
        public void LayersLieOverTheWorldsOwnAndAreToldInForce()
        {
            var told = new List<float>();
            BSScene.Instance().events.OnPhysicsMoveSpeedChanged.AddListener(told.Add);
            try
            {
                var zone = _settings.PhysicsLayers.Add(BSPhysicsLayers.Source.Zone, BSPhysicsChanges.Parse("physics_move_speed=12", out _));
                Assert.That(_settings.PhysicsMoveSpeed, Is.EqualTo(12f));
                _settings.PhysicsMoveSpeed = 5f;   // the world's own changes under it
                Assert.That(_settings.PhysicsMoveSpeed, Is.EqualTo(12f));
                var signed = _settings.PhysicsLayers.Add(BSPhysicsLayers.Source.Signed, BSPhysicsChanges.Parse("physics_move_speed=20", out _));
                Assert.That(_settings.PhysicsMoveSpeed, Is.EqualTo(20f));
                _settings.PhysicsLayers.Remove(signed);
                _settings.PhysicsLayers.Remove(zone);
                Assert.That(_settings.PhysicsMoveSpeed, Is.EqualTo(5f));
                Assert.That(told, Is.EqualTo(new[] { 12f, 12f, 20f, 12f, 5f }));
            }
            finally
            {
                BSScene.Instance().events.OnPhysicsMoveSpeedChanged.RemoveListener(told.Add);
            }
        }

        [Test]
        public void JumpCrouchAndGrabComeFromTheSiteAndTheLayers()
        {
            _settings.ApplySite(Site(("enable_jump", false)));
            Assert.That(_settings.EnableJump, Is.False);
            var zone = _settings.PhysicsLayers.Add(BSPhysicsLayers.Source.Zone, BSPhysicsChanges.Parse("enable_jump=on;enable_grab=off", out _));
            Assert.That(_settings.EnableJump, Is.True);
            Assert.That(_settings.EnableGrab, Is.False);
            _settings.PhysicsLayers.Remove(zone);
            Assert.That(_settings.EnableJump, Is.False);
            Assert.That(_settings.EnableGrab, Is.True);
        }
    }
}
