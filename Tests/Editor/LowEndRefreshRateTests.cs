using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// BSLowEndRefreshRate: on the older standalone headsets it takes the place of the world's own refresh rate, whoever
    /// set that and whenever; on every other device the world's rate is asked for as before.
    /// </summary>
    public class LowEndRefreshRateTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        readonly List<float> _asked = new List<float>();
        BSScene _scene;
        BSSceneSettings _settingsBefore;
        Func<bool> _lowEndBefore;
        UnityAction<float> _listener;

        [SetUp]
        public void SetUp()
        {
            _scene = BSScene.Instance();
            _settingsBefore = _scene.settings;
            _lowEndBefore = _scene.events.IsLowEndMobile;
            _scene.settings = new BSSceneSettings("low-end-refresh-rate-test");
            _listener = rate => _asked.Add(rate);
            _scene.events.OnRefreshRateChanged.AddListener(_listener);
            OnA(lowEnd: true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _made)
            {
                if (!go) continue;
                go.GetComponent<BSLowEndRefreshRate>().DestroyStuff(); // edit mode sends no OnDisable
                UnityEngine.Object.DestroyImmediate(go);
            }
            _made.Clear();
            _scene.events.OnRefreshRateChanged.RemoveListener(_listener);
            _scene.events.IsLowEndMobile = _lowEndBefore;
            if (_scene.settings?.parentTransform != null) UnityEngine.Object.DestroyImmediate(_scene.settings.parentTransform.gameObject);
            _scene.settings = _settingsBefore;
            _asked.Clear();
        }

        void OnA(bool lowEnd) => _scene.events.IsLowEndMobile = () => lowEnd;

        BSLowEndRefreshRate Add(float rate)
        {
            var go = new GameObject("rate");
            _made.Add(go);
            var component = go.AddComponent<BSLowEndRefreshRate>();
            component.RefreshRate = rate;
            component.StartStuff(); // in Play, next frame
            return component;
        }

        float Last => _asked[_asked.Count - 1];

        [Test]
        public void AnOlderHeadsetGetsItsOwnRate_WhateverTheWorldSets()
        {
            _scene.settings.RefreshRate = 90f;
            Add(72f);
            Assert.AreEqual(72f, Last);

            _scene.settings.RefreshRate = 120f; // a page, BS Settings or altvr.app, later
            Assert.AreEqual(72f, Last);
            Assert.AreEqual(120f, _scene.settings.RefreshRate, "the world's own value is kept for when this goes");
        }

        [Test]
        public void EveryOtherDeviceKeepsTheWorldsRate()
        {
            OnA(lowEnd: false);
            _scene.settings.RefreshRate = 90f;
            int before = _asked.Count;
            var component = Add(72f);
            component.RefreshRate = 80f;
            Assert.AreEqual(before, _asked.Count, "nothing is asked of a Quest 3 or a PC");
            _scene.settings.RefreshRate = 120f;
            Assert.AreEqual(120f, Last);
        }

        [Test]
        public void AChangeInPlayIsAskedForAtOnce_AndOnlyOnce()
        {
            var component = Add(72f);
            int before = _asked.Count;
            component.RefreshRate = 90f;
            component.RefreshRate = 90f;
            Assert.AreEqual(before + 1, _asked.Count);
            Assert.AreEqual(90f, Last);
        }

        [Test]
        public void WhenItGoesTheWorldsRateIsBack()
        {
            _scene.settings.RefreshRate = 90f;
            var component = Add(72f);
            component.DestroyStuff();
            Assert.AreEqual(90f, Last);
        }

        [Test]
        public void TheLastOneEnabledWins_AndTheOneUnderItComesBack()
        {
            Add(72f);
            var second = Add(80f);
            Assert.AreEqual(80f, Last);
            second.DestroyStuff();
            Assert.AreEqual(72f, Last);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void ARateThatIsNoneLeavesTheWorldsOwn(float rate)
        {
            _scene.settings.RefreshRate = 90f;
            var component = Add(72f);
            component.RefreshRate = rate;
            Assert.AreEqual(90f, Last);
        }

        [Test]
        public void ItReportsLoadedSoTheWorldCanOpen()
        {
            Assert.IsTrue(Add(72f).IsLoaded);
        }
    }
}
