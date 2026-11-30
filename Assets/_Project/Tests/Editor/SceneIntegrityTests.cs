using System.Linq;
using NUnit.Framework;
using Pvz.Runtime;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Pvz.Editor.Tests
{
    /// <summary>
    /// Cheap guard for manual scene/prefab edits (e.g. an artist replacing models):
    /// every serialized reference of the game objects is set and the boxes match the shift settings.
    /// </summary>
    public class SceneIntegrityTests
    {
        [OneTimeSetUp]
        public void OpenScene() => EditorSceneManager.OpenScene(PvzSceneBuilder.ScenePath, OpenSceneMode.Single);

        [OneTimeTearDown]
        public void CloseScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void SceneIsInBuildSettings()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == PvzSceneBuilder.ScenePath));
        }

        [TestCase(typeof(ShiftDirector))]
        [TestCase(typeof(FeedbackEffects))]
        [TestCase(typeof(ThemeButton))]
        [TestCase(typeof(CounterSkin))]
        [TestCase(typeof(CareerKeeper))]
        [TestCase(typeof(HandScanner))]
        [TestCase(typeof(SecretPistol))]
        [TestCase(typeof(CounterBoard))]
        [TestCase(typeof(ShiftSummaryPanel))]
        [TestCase(typeof(MrSessionSetup))]
        [TestCase(typeof(SupplyHatch))]
        [TestCase(typeof(ScannerHolder))]
        [TestCase(typeof(RoomMesh))]
        [TestCase(typeof(BagDispenser))]
        [TestCase(typeof(DifficultyButton))]
        [TestCase(typeof(RecenterButton))]
        [TestCase(typeof(ScenePermissionGate))]
        public void AllObjectReferencesAreAssigned(System.Type componentType)
        {
            var components = Object.FindObjectsByType(componentType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.IsNotEmpty(components, $"{componentType.Name} missing in the scene");
            foreach (var component in components)
            {
                var so = new SerializedObject(component);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    Assert.IsNotNull(it.objectReferenceValue, $"{componentType.Name}.{it.propertyPath} is not assigned");
                }
            }
        }

        [Test]
        public void CustomerPrefabReferencesAreAssigned()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<Customer>("Assets/_Project/Prefabs/Customer.prefab");
            Assert.IsNotNull(prefab);
            foreach (var component in new Component[] { prefab, prefab.GetComponent<CustomerVoice>() })
            {
                Assert.IsNotNull(component, "the customer has a voice");
                var it = new SerializedObject(component).GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType == SerializedPropertyType.ObjectReference)
                        Assert.IsNotNull(it.objectReferenceValue, $"{component.GetType().Name}.{it.propertyPath} is not assigned");
                }
            }
        }

        [Test]
        public void ItmoArtKeepsTheScannableQrBoxes()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Art/Fonts/Tiny5 Duo SDF.asset");
            Assert.IsNotNull(font);
            Assert.AreEqual("Assets/_Project/Art/Fonts/Tiny5Duo-Regular.ttf",
                AssetDatabase.GetAssetPath(new SerializedObject(font).FindProperty("m_SourceFontFile").objectReferenceValue));

            var model = Resources.Load<GameObject>("ITMO/ITMO_Box");
            Assert.IsNotNull(model);
            Assert.IsTrue(model.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.Contains("ITMO_Front")));

            var box = AssetDatabase.LoadAssetAtPath<QrBox>("Assets/_Project/Prefabs/Box_Supply.prefab");
            Assert.IsNotNull(box);
            foreach (var face in new[] { "Top", "Front", "Back", "Left", "Right" })
                Assert.IsNotNull(box.transform.Find($"QR_{face}"), $"missing QR_{face}");
        }

        [Test]
        public void ParcelShapesKeepTheirColliderAndQrLabelsOnTheBox()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<QrBox>("Assets/_Project/Prefabs/Box_Supply.prefab");
            var shapes = new[]
            {
                ("BOX-001", new Vector3(0.34f, 0.26f, 0.34f)),
                ("BOX-002", new Vector3(0.25f, 0.22f, 0.62f)),
                ("BOX-003", new Vector3(0.48f, 0.12f, 0.40f)),
                ("BOX-103", new Vector3(0.58f, 0.60f, 0.50f)),
                ("BOX-104", new Vector3(0.30f, 0.44f, 0.32f)),
            };
            foreach (var (id, expected) in shapes)
            {
                var box = Object.Instantiate(prefab);
                try
                {
                    box.AssignId(id, null);
                    var size = box.GetComponent<BoxCollider>().size;
                    Assert.Less(Vector3.Distance(size, expected), 0.001f, id);
                    var visual = box.transform.Find("ITMO_Visual");
                    Assert.IsNotNull(visual, id);
                    Assert.AreEqual(expected.x / 0.34f, visual.localScale.x, 0.001f, id);
                    Assert.AreEqual(expected.y / 0.26f, visual.localScale.y, 0.001f, id);
                    Assert.AreEqual(expected.z / 0.34f, visual.localScale.z, 0.001f, id);
                    var logo = visual.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "ITMO_Front");
                    Assert.LessOrEqual(logo.bounds.size.x, 0.22f, $"{id} logo must not stretch horizontally");
                    Assert.LessOrEqual(logo.bounds.size.y, 0.08f, $"{id} logo must not stretch vertically");
                    Assert.AreEqual(-expected.z / 2f - 0.0065f, box.transform.InverseTransformPoint(logo.bounds.center).z, 0.01f, id);
                    Assert.AreEqual(-1f, logo.sharedMaterial.GetTextureScale("_BaseMap").x, $"{id} front logo must read forwards");
                    var topLogo = visual.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "ITMO_Top");
                    Assert.AreEqual(-1f, topLogo.sharedMaterial.GetTextureScale("_BaseMap").x, $"{id} top logo must read forwards");
                    Assert.AreEqual(-1f, topLogo.sharedMaterial.GetTextureScale("_BaseMap").y, $"{id} top logo must not be upside down");
                    var flaps = visual.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.Contains("Flap"));
                    Assert.Greater(topLogo.bounds.min.y, flaps.Max(r => r.bounds.max.y), $"{id} top logo must be above the flaps");
                    Assert.AreEqual(expected.y / 2f + 0.021f, box.transform.Find("QR_Top").localPosition.y, 0.001f, id);
                    Assert.AreEqual(-expected.z / 2f - 0.011f, box.transform.Find("QR_Front").localPosition.z, 0.001f, id);
                    foreach (var side in new[] { "Top", "Front", "Back", "Left", "Right" })
                        Assert.LessOrEqual(box.transform.Find($"QR_{side}").localScale.x, 0.072f, id);
                }
                finally { Object.DestroyImmediate(box.gameObject); }
            }
        }

        [Test]
        public void ParcelBagHasTheItmoPrintOnBothSides()
        {
            var bag = AssetDatabase.LoadAssetAtPath<ParcelBag>("Assets/_Project/Prefabs/ParcelBag.prefab");
            var print = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Textures/ITMO_Bag.png");
            Assert.IsNotNull(bag);
            Assert.IsNotNull(print);
            foreach (var side in new[] { "PrintFront", "PrintBack" })
            {
                var face = bag.transform.Find(side);
                Assert.IsNotNull(face, side);
                Assert.AreSame(print, face.GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap"), side);
                Assert.AreEqual(0f, face.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_Cull"), side);
                Assert.AreEqual(-1f, face.GetComponent<MeshRenderer>().sharedMaterial.GetTextureScale("_BaseMap").x, side);
                var outward = side == "PrintFront" ? Vector3.forward : Vector3.back;
                var normal = face.TransformDirection(face.GetComponent<MeshFilter>().sharedMesh.normals[0]);
                Assert.Greater(Vector3.Dot(normal, outward), 0.9f, $"{side} print faces out, not into the bag");
            }
            Assert.IsNull(bag.transform.Find("Logo"));
        }

        [Test]
        public void FiveCustomerLooksHaveTexturedCowboyHats()
        {
            var hat = Resources.Load<GameObject>("Hats/CowboyHat");
            Assert.IsNotNull(hat);
            var parts = hat.GetComponentsInChildren<MeshRenderer>().Select(r => r.name).ToArray();
            foreach (var part in new[] { "Brim", "Crown", "Band", "Buckle" })
                Assert.IsTrue(parts.Any(name => name.Contains(part)), $"missing cowboy hat {part}");
            for (var i = 0; i < 5; i++)
                Assert.IsNotNull(Resources.Load<Texture2D>($"Hats/Hat_{i}"), $"missing hat texture {i}");
        }

        [Test]
        public void CustomerFaceModelHasFiveShapesForEveryFeature()
        {
            var face = Resources.Load<GameObject>("Faces/FaceParts");
            Assert.IsNotNull(face);
            var names = face.GetComponentsInChildren<MeshRenderer>().Select(r => r.name).ToArray();
            for (var i = 0; i < 5; i++)
            {
                foreach (var part in new[] { "Mouth", "Nose", "Ears" })
                    Assert.Contains($"{part}_{i}", names);
                Assert.Contains($"Eyes_{i}_White", names);
                Assert.Contains($"Eyes_{i}_Iris", names);
            }
        }

        [Test]
        public void CustomerFaceLooksForwardAndHatRestsOnHead()
        {
            var customer = AssetDatabase.LoadAssetAtPath<Customer>("Assets/_Project/Prefabs/Customer.prefab");
            var body = customer.transform.Find("Body");
            var face = body.Find("FaceParts");
            var hat = body.Find("CowboyHat");
            var head = body.Find("Head");
            var eye = face.GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == "Eyes_0_White");
            var eyeCenter = eye.transform.TransformPoint(eye.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            Assert.Greater(customer.transform.InverseTransformPoint(eyeCenter).z, 0.08f, "eyes belong on the front of the head");
            Assert.AreEqual(0.10f, hat.localPosition.y - head.localPosition.y, 0.02f, "hat brim rests above the eyes and touches the head");
            var buckle = hat.GetComponentsInChildren<MeshRenderer>().First(r => r.name.Contains("Buckle"));
            Assert.Greater(customer.transform.InverseTransformPoint(buckle.bounds.center).z, 0.08f, "hat buckle faces forward");
            var brim = hat.GetComponentsInChildren<MeshRenderer>().First(r => r.name.Contains("Brim"));
            Assert.Greater(brim.bounds.min.y, eye.bounds.max.y + 0.02f, "hat brim must not cover the eyes");
        }

        [Test]
        public void SuppliedPaymentSoundIsAvailable()
        {
            var clip = Resources.Load<AudioClip>("Audio/Payment");
            Assert.IsNotNull(clip, "missing payment sound");
            Assert.Greater(clip.length, 0.1f, "payment sound is empty");
        }

        /// <summary>T036: no box stands in the room before the shift; the stock drops out of the supply hatch.</summary>
        [Test]
        public void NoBoxesBeforeTheShift_TheHatchIsThere()
        {
            Assert.IsEmpty(Object.FindObjectsByType<QrBox>(FindObjectsSortMode.None));
            var hatch = Object.FindFirstObjectByType<SupplyHatch>();
            Assert.IsNotNull(hatch);
            var director = Object.FindFirstObjectByType<ShiftDirector>();
            Assert.AreSame(hatch, new SerializedObject(director).FindProperty("hatch").objectReferenceValue);
            var settings = AssetDatabase.LoadAssetAtPath<ShiftSettings>(PvzSceneBuilder.SettingsPath);
            Assert.IsNotEmpty(settings.SpareBoxes, "a few spare boxes fall out with the stock");
            Assert.IsEmpty(settings.SpareBoxes.Select(b => b.orderNumber).Intersect(settings.Boxes.Concat(settings.SupplyBoxes).Select(b => b.orderNumber)),
                "spare boxes are other days' orders");
            Assert.IsEmpty(settings.SpareBoxes.Select(b => b.boxId).Intersect(settings.Boxes.Concat(settings.SupplyBoxes).Select(b => b.boxId)),
                "a spare box id must not repeat a box of the shift or the delivery");
        }

        [Test]
        public void EditorOnlyHelpers_AreStrippedFromBuilds_AndSimulatorStartsInactive()
        {
            var setup = new SerializedObject(Object.FindFirstObjectByType<MrSessionSetup>());
            var simulator = (GameObject)setup.FindProperty("editorSimulator").objectReferenceValue;
            var mockRoom = (GameObject)setup.FindProperty("editorMockRoom").objectReferenceValue;

            Assert.AreEqual("EditorOnly", simulator.tag);
            Assert.IsFalse(simulator.activeSelf, "an active simulator would replace the real HMD on the headset");
            Assert.AreEqual("EditorOnly", mockRoom.tag);
        }

        [Test]
        public void GameplayObjects_LiveUnderThePlayArea()
        {
            var playArea = (Transform)new SerializedObject(Object.FindFirstObjectByType<MrSessionSetup>())
                .FindProperty("playArea").objectReferenceValue;
            foreach (var box in Object.FindObjectsByType<QrBox>(FindObjectsSortMode.None))
                Assert.IsTrue(box.transform.IsChildOf(playArea), box.name);
            Assert.IsTrue(Object.FindFirstObjectByType<HandScanner>().transform.IsChildOf(playArea));
            Assert.IsTrue(Object.FindFirstObjectByType<HandoverZone>().transform.IsChildOf(playArea));
        }

        [Test]
        public void DifficultyPresets_ShareTheSceneBoxLayout()
        {
            var normal = AssetDatabase.LoadAssetAtPath<ShiftSettings>(PvzSceneBuilder.SettingsPath);
            foreach (var path in new[] { PvzSceneBuilder.EasySettingsPath, PvzSceneBuilder.HardSettingsPath })
            {
                var preset = AssetDatabase.LoadAssetAtPath<ShiftSettings>(path);
                Assert.IsNotNull(preset, path);
                CollectionAssert.AreEqual(normal.Boxes.Select(b => b.boxId + b.orderNumber),
                    preset.Boxes.Select(b => b.boxId + b.orderNumber), $"{path}: boxes must match the scene");
            }
        }

        [Test]
        public void DifficultyPresets_ShareTheSupplyLayout()
        {
            var normal = AssetDatabase.LoadAssetAtPath<ShiftSettings>(PvzSceneBuilder.SettingsPath);
            foreach (var path in new[] { PvzSceneBuilder.EasySettingsPath, PvzSceneBuilder.HardSettingsPath })
            {
                var preset = AssetDatabase.LoadAssetAtPath<ShiftSettings>(path);
                CollectionAssert.AreEqual(normal.SupplyBoxes.Select(b => b.boxId + b.orderNumber),
                    preset.SupplyBoxes.Select(b => b.boxId + b.orderNumber), $"{path}: supply must match");
            }
        }

        /// <summary>T016: the delivery brings an order easy to mix up with one in the warehouse.</summary>
        [TestCase(PvzSceneBuilder.SettingsPath)]
        [TestCase(PvzSceneBuilder.HardSettingsPath)]
        public void Presets_ContainALookAlikePair(string settingsPath)
        {
            var numbers = AllOrderNumbers(settingsPath);
            Assert.IsTrue(numbers.Any(a => numbers.Any(b => Core.OrderNumbers.LookAlike(a, b))),
                $"{settingsPath}: no «похожие заказы» among {string.Join(", ", numbers)}");
        }

        /// <summary>T023: «заказ состоит из большого количества товаров» — the delivery brings an order of 3+ boxes.</summary>
        [TestCase(PvzSceneBuilder.SettingsPath)]
        [TestCase(PvzSceneBuilder.HardSettingsPath)]
        public void Presets_DeliverABigOrder(string settingsPath)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ShiftSettings>(settingsPath);
            var biggest = settings.SupplyBoxes.GroupBy(b => b.orderNumber).Max(g => g.Count());
            Assert.GreaterOrEqual(biggest, 3, $"{settingsPath}: no big order in the delivery");
        }

        private static string[] AllOrderNumbers(string settingsPath)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ShiftSettings>(settingsPath);
            return settings.Boxes.Concat(settings.SupplyBoxes).Select(b => b.orderNumber).Distinct().ToArray();
        }

        [TestCase(PvzSceneBuilder.SettingsPath)]
        [TestCase(PvzSceneBuilder.EasySettingsPath)]
        [TestCase(PvzSceneBuilder.HardSettingsPath)]
        public void ShiftSettings_DeliveryIsValidForTheWarehouse(string settingsPath)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ShiftSettings>(settingsPath);
            var catalog = new Core.BoxCatalog(settings.Boxes.Select(b => new Core.BoxRecord(new Core.BoxId(b.boxId), b.orderNumber)));
            var plan = settings.CreateSupplyPlan();
            using (var shift = new Core.Shift(catalog, new Core.SystemRandomSource(1), settings.CreateScoringRules(), plan))
            {
                Assert.DoesNotThrow(() => shift.ExpectDelivery(plan.Boxes),
                    "supply boxes must have unique ids and new order numbers");
            }
        }

        [Test]
        public void PlaneDetection_IsSavedDisabled_UntilTheSceneIsPermitted()
        {
            Assert.IsFalse(Object.FindFirstObjectByType<UnityEngine.XR.ARFoundation.ARPlaneManager>(FindObjectsInactive.Include).enabled,
                "Meta requires USE_SCENE before plane detection starts; ScenePermissionGate enables it");
        }

        [Test]
        public void RoomMesh_IsAnInvisibleCollider_UnderTheXrOrigin_SavedDisabled()
        {
            var manager = Object.FindFirstObjectByType<UnityEngine.XR.ARFoundation.ARMeshManager>(FindObjectsInactive.Include);
            Assert.IsNotNull(manager, "T041: the room mesh");
            Assert.IsFalse(manager.enabled, "Meta gives the mesh only with USE_SCENE; ScenePermissionGate enables it");
            Assert.IsNotNull(manager.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>(), "meshes come in session space");
            Assert.IsNull(manager.GetComponent<Unity.XR.CoreUtils.XROrigin>(), "a child of the XR Origin, not on it");
            Assert.IsNotNull(manager.meshPrefab);
            Assert.IsNotNull(manager.meshPrefab.GetComponent<MeshCollider>(), "boxes collide with the real furniture");
            Assert.IsNull(manager.meshPrefab.GetComponent<MeshRenderer>(), "nothing is drawn over the passthrough");
            Assert.AreEqual(manager, new SerializedObject(Object.FindFirstObjectByType<ScenePermissionGate>()).FindProperty("meshes").objectReferenceValue);
        }

        [Test]
        public void BoxesHaveGrabAndPhysics()
        {
            foreach (var box in Object.FindObjectsByType<QrBox>(FindObjectsSortMode.None))
            {
                Assert.IsNotNull(box.GetComponent<Rigidbody>(), box.name);
                Assert.IsNotNull(box.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(), box.name);
                Assert.IsNotNull(box.GetComponent<Collider>(), box.name);
            }
        }
    }
}
