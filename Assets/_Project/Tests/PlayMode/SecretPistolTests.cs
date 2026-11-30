using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Pvz.Runtime.Tests
{
    public class SecretPistolTests
    {
        [UnityTest]
        public IEnumerator ThreeCompletedGamesRevealThePistol()
        {
            var key = SecretPistol.CompletedGamesKey;
            var hadSavedValue = PlayerPrefs.HasKey(key);
            var savedValue = PlayerPrefs.GetInt(key);
            PlayerPrefs.SetInt(key, 0);
            try
            {
                yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
                var pistol = Object.FindFirstObjectByType<SecretPistol>();
                Assert.IsNotNull(pistol);
                Assert.IsFalse(pistol.IsUnlocked);
                Assert.IsFalse(pistol.GetComponent<XRGrabInteractable>().enabled);
                Assert.IsTrue(pistol.GetComponentsInChildren<MeshRenderer>().Length > 8, "the low-poly model is present");
                pistol.RecordCompletedGame();
                pistol.RecordCompletedGame();
                Assert.IsFalse(pistol.IsUnlocked);
                pistol.RecordCompletedGame();
                Assert.IsTrue(pistol.IsUnlocked);
                Assert.IsTrue(pistol.GetComponent<XRGrabInteractable>().enabled);
                Assert.AreEqual(3, PlayerPrefs.GetInt(key));
                pistol.RecordCompletedGame();
                Assert.AreEqual(3, PlayerPrefs.GetInt(key), "the count is capped after unlocking");
            }
            finally
            {
                if (hadSavedValue) PlayerPrefs.SetInt(key, savedValue);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator ShotVisitorFallsAndFreesTheCounter()
        {
            var key = SecretPistol.CompletedGamesKey;
            var hadSavedValue = PlayerPrefs.HasKey(key);
            var savedValue = PlayerPrefs.GetInt(key);
            PlayerPrefs.SetInt(key, 3);
            try
            {
                yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
                var director = Object.FindFirstObjectByType<ShiftDirector>();
                var pistol = Object.FindFirstObjectByType<SecretPistol>();
                director.UseStockSeed(12345);
                director.UseLostChance(0);
                director.Begin(director.DifficultyButtons[0].Settings);
                var deadline = Time.realtimeSinceStartup + 30f;
                while (!director.Desk.HasCustomer && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(director.Desk.HasCustomer);
                var victim = director.CurrentCustomer;
                var target = victim.transform.TransformPoint(new Vector3(0f, 1.05f, 0.12f));
                pistol.transform.position = target + victim.transform.forward * 0.7f;
                pistol.transform.rotation = Quaternion.LookRotation(target - pistol.transform.position);
                Physics.SyncTransforms();
                pistol.Fire();
                Assert.AreEqual(1, pistol.ShotsFired);
                Assert.IsTrue(victim.IsDead, "the ray hit the visitor: " + pistol.LastHit);
                Assert.IsFalse(director.Desk.HasCustomer, "the next visitor can use the counter");
                Assert.IsNull(director.CurrentCustomer);
            }
            finally
            {
                if (hadSavedValue) PlayerPrefs.SetInt(key, savedValue);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }
    }
}
