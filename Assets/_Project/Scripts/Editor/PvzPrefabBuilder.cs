using System.Linq;
using Pvz.Runtime;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using static Pvz.Editor.PvzAssetFactory;

namespace Pvz.Editor
{
    /// <summary>Builds the prototype prefabs from primitives. Re-running overwrites them.</summary>
    internal sealed class PvzPrefabBuilder
    {
        // Box dimensions (m)
        public static readonly Vector3 BoxSize = new Vector3(0.34f, 0.26f, 0.34f);
        public const float CounterHeight = 1.04f;

        private readonly TMP_FontAsset _font;

        private Material _itmoCardboard, _itmoLabel, _itmoTopLabel, _hatLeather, _hatBand, _hatBuckle, _counterBody, _counterTop,
            _accent, _boardBack, _zone, _scannerBody, _scannerAccent, _screen, _beam, _skin, _shirt, _eyes, _bubble, _button;

        public PvzPrefabBuilder(TMP_FontAsset font)
        {
            _font = font;
            CreateMaterials();
        }

        private void CreateMaterials()
        {
            _itmoCardboard = Lit("ITMO_Cardboard", Color.white);
            _itmoLabel = Lit("ITMO_Label", Color.white);
            _itmoCardboard.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Resources/ITMO/Cardboard.png"));
            _itmoLabel.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Resources/ITMO/Label.png"));
            _itmoLabel.SetTextureScale("_BaseMap", new Vector2(-1f, 1f));
            _itmoLabel.SetTextureOffset("_BaseMap", new Vector2(1f, 0f));
            _itmoLabel.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(_itmoCardboard);
            EditorUtility.SetDirty(_itmoLabel);
            _itmoTopLabel = Lit("ITMO_LabelTop", Color.white);
            _itmoTopLabel.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Resources/ITMO/Label.png"));
            _itmoTopLabel.SetTextureScale("_BaseMap", new Vector2(-1f, -1f));
            _itmoTopLabel.SetTextureOffset("_BaseMap", Vector2.one);
            _itmoTopLabel.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(_itmoTopLabel);
            _hatLeather = Lit("CowboyLeather", Color.white);
            _hatLeather.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Resources/Hats/Hat_0.png"));
            EditorUtility.SetDirty(_hatLeather);
            _hatBand = Lit("CowboyBand", new Color(0.095f, 0.055f, 0.035f));
            _hatBuckle = Lit("CowboyBuckle", new Color(0.72f, 0.5f, 0.18f));
            _counterBody = Lit("CounterBody", new Color(0.2f, 0.24f, 0.3f));
            _counterTop = Lit("CounterTop", new Color(0.86f, 0.76f, 0.6f), 0.35f);
            _accent = Lit("Accent", new Color(0.95f, 0.55f, 0.15f));
            _boardBack = Unlit("BoardBack", new Color(0.07f, 0.09f, 0.13f));
            _zone = UnlitTransparent("HandoverZone", new Color(0.3f, 0.95f, 0.45f, 0.28f));
            _scannerBody = Lit("ScannerBody", new Color(0.16f, 0.17f, 0.19f), 0.4f);
            _scannerAccent = Lit("ScannerAccent", new Color(0.98f, 0.8f, 0.15f));
            _screen = Unlit("ScannerScreen", new Color(0.03f, 0.05f, 0.06f));
            _beam = Unlit("ScannerBeam", new Color(1f, 0.15f, 0.1f));
            _skin = Lit("Skin", new Color(0.96f, 0.8f, 0.68f));
            _shirt = Lit("CustomerShirt", Color.white);
            _eyes = Unlit("Eyes", new Color(0.05f, 0.05f, 0.07f));
            _bubble = Unlit("SpeechBubble", new Color(0.98f, 0.98f, 0.96f));
            _button = Lit("RestartButton", new Color(0.95f, 0.45f, 0.15f));
        }

        /// <summary>Generic box for supply deliveries: its id and QR texture are assigned at runtime.</summary>
        public string SupplyBox() => Box("BOX-SUPPLY", Unlit("QR_Supply", Color.white), "Box_Supply");

        public string Box(string boxId) => Box(boxId, Unlit($"QR_{boxId}", Color.white, QrTexture(boxId)), $"Box_{boxId}");

        private string Box(string boxId, Material qrMat, string prefabName)
        {
            var root = new GameObject(prefabName);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var collider = root.AddComponent<BoxCollider>();
            collider.size = BoxSize;
            // T037: carried fast by the hand a box must still hit the others (no passing through them), and cardboard grips
            // the shelves and the other boxes.
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            collider.sharedMaterial = PhysicMaterialAsset("Cardboard", 0.6f, 0.8f, 0.05f);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Resources/ITMO/ITMO_Box.fbx");
            if (model == null) throw new System.IO.FileNotFoundException("The ITMO box model is missing.");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "ITMO_Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = renderer.name == "ITMO_Front" ? _itmoLabel
                    : renderer.name == "ITMO_Top" ? _itmoTopLabel : _itmoCardboard;

            var label = 0.15f;
            var hx = BoxSize.x / 2f + 0.002f;
            var hy = BoxSize.y / 2f + 0.003f;
            var hz = BoxSize.z / 2f + 0.002f;
            var labels = new System.Collections.Generic.List<Renderer>();
            labels.Add(Primitive(PrimitiveType.Quad, "QR_Top", root.transform, new Vector3(0.115f, hy + 0.018f, 0.095f), Vector3.one * label * 0.48f, qrMat,
                localRot: Quaternion.Euler(90, 0, 0)).GetComponent<Renderer>());
            labels.Add(Primitive(PrimitiveType.Quad, "QR_Front", root.transform, new Vector3(0.115f, 0.075f, -hz - 0.009f), Vector3.one * label * 0.48f, qrMat).GetComponent<Renderer>());
            labels.Add(Primitive(PrimitiveType.Quad, "QR_Back", root.transform, new Vector3(0, 0, hz), Vector3.one * label, qrMat,
                localRot: Quaternion.Euler(0, 180, 0)).GetComponent<Renderer>());
            labels.Add(Primitive(PrimitiveType.Quad, "QR_Left", root.transform, new Vector3(-hx, 0, 0), Vector3.one * label, qrMat,
                localRot: Quaternion.Euler(0, 90, 0)).GetComponent<Renderer>());
            labels.Add(Primitive(PrimitiveType.Quad, "QR_Right", root.transform, new Vector3(hx, 0, 0), Vector3.one * label, qrMat,
                localRot: Quaternion.Euler(0, -90, 0)).GetComponent<Renderer>());

            var grab = root.AddComponent<XRGrabInteractable>();
            grab.useDynamicAttach = true;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = false;

            var box = root.AddComponent<QrBox>();
            box.Configure(boxId, grab, rb, labels.ToArray());
            return SavePrefab(root, prefabName);
        }

        public string Scanner()
        {
            var root = new GameObject("HandScanner");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var grip = Primitive(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0, -0.055f, -0.03f),
                new Vector3(0.035f, 0.11f, 0.04f), _scannerBody, true, Quaternion.Euler(-15, 0, 0));
            Primitive(PrimitiveType.Cube, "Head", root.transform, new Vector3(0, 0.015f, 0.01f),
                new Vector3(0.065f, 0.05f, 0.15f), _scannerBody, true);
            Primitive(PrimitiveType.Cube, "Nose", root.transform, new Vector3(0, 0.015f, 0.09f),
                new Vector3(0.07f, 0.055f, 0.012f), _scannerAccent);
            Primitive(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0, -0.02f, 0.0f),
                new Vector3(0.012f, 0.025f, 0.012f), _scannerAccent);

            var screenRoot = new GameObject("Screen").transform;
            screenRoot.SetParent(root.transform, false);
            // Tilted towards the player and lifted so the whole screen stays above the head (top at y = 0.04):
            // at 75° its lower edge is 0.0375 * cos 75° ≈ 0.01 below the centre.
            screenRoot.localPosition = new Vector3(0, 0.052f, -0.005f);
            screenRoot.localRotation = Quaternion.Euler(75, 0, 0);
            var screenBack = Primitive(PrimitiveType.Quad, "ScreenBack", screenRoot, Vector3.zero, new Vector3(0.06f, 0.075f, 1f), _screen,
                localRot: Quaternion.identity);
            var screenText = Text("ScreenText", screenRoot, new Vector3(0, 0, -0.001f), new Vector2(0.055f, 0.068f),
                "Наведите на QR", _font, Color.white, 0.25f);

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(root.transform, false);
            muzzle.localPosition = new Vector3(0, 0.015f, 0.1f);

            var attach = new GameObject("Attach").transform;
            attach.SetParent(root.transform, false);
            attach.localPosition = grip.transform.localPosition;

            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(root.transform, false);
            var beam = beamGo.AddComponent<LineRenderer>();
            beam.sharedMaterial = _beam;
            beam.widthMultiplier = 0.004f;
            beam.positionCount = 2;
            beam.useWorldSpace = true;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.enabled = false;

            // T043 (#83): the scanner speaks Russian (clips recorded by tools/make-voice.ps1), from the hand that holds it.
            var voiceSource = root.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 1f;
            voiceSource.minDistance = 0.4f;
            voiceSource.maxDistance = 8f;
            voiceSource.dopplerLevel = 0f; // a swung scanner must not wobble the voice's pitch
            static AudioClip Voice(string key)
            {
                var path = $"{VoiceDir}/{key}.wav";
                // Loaded with the scene, decoded once: no hitch on Quest at the first scans.
                if (AssetImporter.GetAtPath(path) is AudioImporter importer)
                {
                    var sample = importer.defaultSampleSettings;
                    if (!sample.preloadAudioData || sample.loadType != AudioClipLoadType.DecompressOnLoad)
                    {
                        sample.preloadAudioData = true;
                        sample.loadType = AudioClipLoadType.DecompressOnLoad;
                        importer.defaultSampleSettings = sample;
                        importer.SaveAndReimport();
                    }
                }
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new System.InvalidOperationException($"Voice clip {key}.wav is missing in {VoiceDir} (tools/make-voice.ps1)");
                return clip;
            }
            root.AddComponent<ScannerVoice>().Configure(voiceSource, Voice("match"), Voice("other"), Voice("done"), Voice("of"),
                Enumerable.Range(0, 21).Select(n => Voice("n" + n)).ToArray(), Enumerable.Range(0, 21).Select(n => Voice("g" + n)).ToArray());

            var grab = root.AddComponent<XRGrabInteractable>();
            grab.attachTransform = attach;
            grab.useDynamicAttach = false;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = false;
            // Picked up by the ray from afar, the scanner comes to the hand like a real handheld one (T033: it used to hang
            // a metre ahead on the ray, awkward to aim and easy to bump into the computer).
            grab.farAttachMode = UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near;

            var scanner = root.AddComponent<HandScanner>();
            scanner.Configure(muzzle, beam, screenText);
            scanner.ConfigureScreenBack(screenBack.GetComponent<Renderer>());
            return SavePrefab(root, "HandScanner");
        }

        public string Pistol()
        {
            var root = new GameObject("SecretPistol");
            var body = root.AddComponent<Rigidbody>();
            body.mass = 0.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.01f, 0f);
            collider.size = new Vector3(0.07f, 0.17f, 0.23f);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Resources/Secret/SecretPistol.fbx");
            if (model == null) throw new System.IO.FileNotFoundException("The secret pistol model is missing.");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "PistolModel";
            var metal = Lit("PistolMetal", new Color(0.12f, 0.15f, 0.18f), 0.3f);
            var grip = Lit("PistolGrip", new Color(0.25f, 0.15f, 0.10f), 0.5f);
            var accent = Lit("PistolAccent", new Color(0.49f, 0.53f, 0.55f), 0.2f);
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = renderer.name.Contains("Grip") || renderer.name.Contains("Magazine") ? grip
                    : renderer.name.Contains("Trigger") || renderer.name.Contains("Sight") || renderer.name.Contains("Muzzle") ? accent : metal;

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(root.transform, false);
            muzzle.localPosition = new Vector3(0f, 0.05f, 0.12f);
            var attach = new GameObject("Attach").transform;
            attach.SetParent(root.transform, false);
            attach.localPosition = new Vector3(0f, -0.055f, -0.055f);
            var grab = root.AddComponent<XRGrabInteractable>();
            grab.attachTransform = attach;
            grab.useDynamicAttach = false;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = false;
            grab.farAttachMode = UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near;
            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;
            root.AddComponent<SecretPistol>().Configure(muzzle, null);
            return SavePrefab(root, "SecretPistol");
        }

        /// <summary>Confetti that bursts up from the handover zone and falls back (emitted on demand, never looping).</summary>
        private static ParticleSystem Confetti(Transform zone)
        {
            var go = new GameObject("Confetti");
            go.transform.SetParent(zone, false);
            go.transform.localPosition = new Vector3(0f, -0.15f, 0f);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // emit upwards
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.9f;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(new Gradient
            {
                colorKeys = new[]
                {
                    new GradientColorKey(new Color(0.35f, 0.9f, 0.45f), 0f), new GradientColorKey(new Color(1f, 0.8f, 0.3f), 0.33f),
                    new GradientColorKey(new Color(0.3f, 0.6f, 1f), 0.66f), new GradientColorKey(new Color(1f, 0.42f, 0.35f), 1f),
                },
            }) { mode = ParticleSystemGradientMode.RandomColor };
            var emission = particles.emission;
            emission.enabled = false; // only explicit bursts (FeedbackEffects.Celebrate)
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 25f;
            shape.radius = 0.12f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = PvzAssetFactory.ParticlesUnlit("Confetti");
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            return particles;
        }

        public string Counter()
        {
            var root = new GameObject("PickupCounter");
            var bodyHeight = CounterHeight - 0.04f;
            Primitive(PrimitiveType.Cube, "Body", root.transform, new Vector3(0, bodyHeight / 2f, 0),
                new Vector3(1.4f, bodyHeight, 0.55f), _counterBody, true);
            Primitive(PrimitiveType.Cube, "Top", root.transform, new Vector3(0, CounterHeight - 0.02f, 0),
                new Vector3(1.5f, 0.04f, 0.65f), _counterTop, true);
            Primitive(PrimitiveType.Cube, "StripeFront", root.transform, new Vector3(0, 0.8f, -0.276f),
                new Vector3(1.4f, 0.08f, 0.004f), _accent);
            Primitive(PrimitiveType.Cube, "StripeBack", root.transform, new Vector3(0, 0.8f, 0.276f),
                new Vector3(1.4f, 0.08f, 0.004f), _accent);
            Text("SignFront", root.transform, new Vector3(0, 0.5f, -0.28f), new Vector2(1.2f, 0.3f), CounterSkin.SignText(PvzComputer.DefaultBrand),
                _font, new Color(0.95f, 0.95f, 0.95f), 3f);
            Text("SignBack", root.transform, new Vector3(0, 0.5f, 0.28f), new Vector2(1.2f, 0.3f), CounterSkin.SignText(PvzComputer.DefaultBrand),
                _font, new Color(0.95f, 0.95f, 0.95f), 3f, localRot: Quaternion.Euler(0, 180, 0));

            // Handover zone (right side of the counter top, from the player's view)
            var zoneGo = new GameObject("HandoverZone");
            zoneGo.transform.SetParent(root.transform, false);
            zoneGo.transform.localPosition = new Vector3(0.38f, CounterHeight + 0.2f, 0.02f);
            var zoneCollider = zoneGo.AddComponent<BoxCollider>();
            zoneCollider.isTrigger = true;
            zoneCollider.size = new Vector3(0.6f, 0.4f, 0.55f);
            zoneGo.AddComponent<HandoverZone>();
            Primitive(PrimitiveType.Quad, "ZonePlate", zoneGo.transform, new Vector3(0, -0.198f, 0),
                new Vector3(0.58f, 0.52f, 1f), _zone, localRot: Quaternion.Euler(90, 0, 0));
            Text("ZoneLabel", zoneGo.transform, new Vector3(0, -0.197f, -0.2f), new Vector2(0.55f, 0.08f), "ЗОНА ВЫДАЧИ",
                _font, Color.white, 1f, localRot: Quaternion.Euler(90, 0, 0));
            zoneGo.AddComponent<FeedbackEffects>().Configure(Confetti(zoneGo.transform));

            // Board above the counter
            var boardGo = new GameObject("CounterBoard");
            boardGo.transform.SetParent(root.transform, false);
            boardGo.transform.localPosition = new Vector3(0, 2.2f, 0.15f);
            Primitive(PrimitiveType.Cube, "Panel", boardGo.transform, Vector3.zero, new Vector3(1.4f, 0.56f, 0.03f), _boardBack);
            Primitive(PrimitiveType.Cube, "Frame", boardGo.transform, new Vector3(0, -0.295f, 0), new Vector3(1.4f, 0.03f, 0.035f), _accent);
            foreach (var side in new[] { -0.76f, 0.76f })
                Primitive(PrimitiveType.Cube, "Post", boardGo.transform, new Vector3(side, -0.58f, 0.0f), new Vector3(0.04f, 1.16f, 0.04f), _counterBody);
            var headline = Text("Headline", boardGo.transform, new Vector3(0, 0.14f, -0.02f), new Vector2(1.3f, 0.2f),
                "Заказ №1435", _font, CounterBoard.Accent, 3f);
            var status = Text("Status", boardGo.transform, new Vector3(0, -0.04f, -0.02f), new Vector2(1.3f, 0.14f),
                "Найдите коробку", _font, CounterBoard.Neutral, 2f);
            var score = Text("Score", boardGo.transform, new Vector3(0, -0.2f, -0.02f), new Vector2(1.3f, 0.09f),
                "Очки: 0    Выдано: 0/3", _font, new Color(0.7f, 0.75f, 0.82f), 1.4f);
            var board = boardGo.AddComponent<CounterBoard>();
            board.Configure(headline, status, score);

            // Order list to the right of the board, turned a little towards the player (hidden until the first customer).
            var listGo = new GameObject("OrderList");
            listGo.transform.SetParent(boardGo.transform, false);
            listGo.transform.localPosition = new Vector3(1.2f, -0.06f, -0.07f);
            listGo.transform.localRotation = Quaternion.Euler(0f, -18f, 0f);
            Primitive(PrimitiveType.Cube, "Panel", listGo.transform, Vector3.zero, new Vector3(0.74f, 0.74f, 0.03f), _boardBack);
            Primitive(PrimitiveType.Cube, "Frame", listGo.transform, new Vector3(0, -0.385f, 0), new Vector3(0.74f, 0.03f, 0.035f), _accent);
            var orderList = Text("Orders", listGo.transform, new Vector3(0, 0, -0.02f), new Vector2(0.68f, 0.68f),
                "<b>ЗАКАЗЫ</b>", _font, new Color(0.88f, 0.9f, 0.94f), 0.8f, TextAlignmentOptions.TopLeft);
            orderList.textWrappingMode = TextWrappingModes.NoWrap; // one visit per line: auto-size shrinks instead of wrapping
            board.ConfigureOrders(orderList, listGo);
            listGo.SetActive(false);

            // Summary panel (covers the board when the shift ends)
            var summaryGo = new GameObject("ShiftSummary");
            summaryGo.transform.SetParent(root.transform, false);
            summaryGo.transform.localPosition = new Vector3(0, 2.05f, 0.1f);
            var summaryRoot = new GameObject("Content");
            summaryRoot.transform.SetParent(summaryGo.transform, false);
            Primitive(PrimitiveType.Cube, "Panel", summaryRoot.transform, Vector3.zero, new Vector3(1.6f, 0.95f, 0.02f), _boardBack);
            var summaryText = Text("Text", summaryRoot.transform, new Vector3(0, 0, -0.015f), new Vector2(1.45f, 0.85f),
                "СМЕНА ЗАВЕРШЕНА", _font, Color.white, 1.6f);
            summaryGo.AddComponent<ShiftSummaryPanel>().Configure(summaryRoot, summaryText);
            summaryRoot.SetActive(false);

            // «Новая смена» and the other menu keys live on the counter computer (T033, PvzSceneBuilder.CreateComputer).

            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0.6f;
            root.AddComponent<FeedbackAudio>();

            // Career themes (T022) repaint the counter's body, top and accents.
            Renderer[] Named(Transform under, params string[] names) => under.GetComponentsInChildren<Renderer>(true)
                .Where(r => System.Array.IndexOf(names, r.name) >= 0).ToArray();
            root.AddComponent<CounterSkin>().Configure(Named(root.transform, "Body", "Post"), Named(root.transform, "Top"),
                Named(root.transform, "StripeFront", "StripeBack", "Frame"),
                root.GetComponentsInChildren<TMPro.TMP_Text>(true).Where(t => t.name == "SignFront" || t.name == "SignBack").ToArray()); // T048: the name of the pickup point
            return SavePrefab(root, "PickupCounter");
        }

        public string Customer()
        {
            var root = new GameObject("Customer");
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            var hitBox = body.gameObject.AddComponent<CapsuleCollider>();
            hitBox.center = new Vector3(0f, 1.0f, 0f);
            hitBox.height = 1.5f;
            hitBox.radius = 0.25f;
            hitBox.isTrigger = true; // shot target without pushing boxes or blocking the scanner's solid-only ray

            var torso = Primitive(PrimitiveType.Capsule, "Torso", body, new Vector3(0, 1.0f, 0), new Vector3(0.42f, 0.5f, 0.3f), _shirt);
            Primitive(PrimitiveType.Capsule, "Legs", body, new Vector3(0, 0.42f, 0), new Vector3(0.32f, 0.42f, 0.24f), _counterBody);
            var armL = Primitive(PrimitiveType.Capsule, "ArmL", body, new Vector3(-0.27f, 1.05f, 0.05f), new Vector3(0.11f, 0.3f, 0.11f), _shirt,
                localRot: Quaternion.Euler(-20, 0, 8));
            var armR = Primitive(PrimitiveType.Capsule, "ArmR", body, new Vector3(0.27f, 1.05f, 0.05f), new Vector3(0.11f, 0.3f, 0.11f), _shirt,
                localRot: Quaternion.Euler(-20, 0, -8));
            Primitive(PrimitiveType.Sphere, "Head", body, new Vector3(0, 1.62f, 0), Vector3.one * 0.26f, _skin);
            var faceModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Resources/Faces/FaceParts.fbx");
            if (faceModel == null) throw new System.IO.FileNotFoundException("The customer face model is missing.");
            var face = (GameObject)PrefabUtility.InstantiatePrefab(faceModel, body);
            face.name = "FaceParts";
            face.transform.localPosition = new Vector3(0, 1.62f, 0);
            face.transform.localRotation = Quaternion.identity;
            var faceWhite = Lit("FaceWhite", new Color(0.94f, 0.92f, 0.86f));
            var faceIris = Lit("FaceIris", new Color(0.08f, 0.055f, 0.045f));
            var (mouthStyle, noseStyle, eyeStyle, earStyle, _) = Pvz.Runtime.Customer.FaceStyles(0);
            foreach (var renderer in face.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = renderer.name.Contains("White") ? faceWhite
                    : renderer.name.Contains("Iris") ? faceIris : _skin;
                var parts = renderer.name.Split('_');
                var style = parts[0] == "Mouth" ? mouthStyle : parts[0] == "Nose" ? noseStyle
                    : parts[0] == "Eyes" ? eyeStyle : earStyle;
                renderer.gameObject.SetActive(parts.Length > 1 && int.TryParse(parts[1], out var index) && index == style);
            }

            var hatModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Resources/Hats/CowboyHat.fbx");
            if (hatModel == null) throw new System.IO.FileNotFoundException("The cowboy hat model is missing.");
            var hat = (GameObject)PrefabUtility.InstantiatePrefab(hatModel, body);
            hat.name = "CowboyHat";
            hat.transform.localPosition = new Vector3(0, 1.72f, 0);
            hat.transform.localRotation = Quaternion.identity;
            foreach (var renderer in hat.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = renderer.name.Contains("Band") ? _hatBand
                    : renderer.name.Contains("Buckle") ? _hatBuckle : _hatLeather;

            var carry = new GameObject("CarryAnchor").transform;
            carry.SetParent(body, false);
            carry.localPosition = new Vector3(0, 1.0f, 0.36f);

            var bubbleGo = new GameObject("SpeechBubble");
            bubbleGo.transform.SetParent(root.transform, false);
            bubbleGo.transform.localPosition = new Vector3(-0.62f, 1.68f, 0); // beside the hat, below the counter board
            // Customers face the player, so the bubble is turned around to read correctly before the billboard kicks in.
            bubbleGo.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var bubbleRoot = new GameObject("Content");
            bubbleRoot.transform.SetParent(bubbleGo.transform, false);
            Primitive(PrimitiveType.Quad, "Background", bubbleRoot.transform, Vector3.zero, new Vector3(0.6f, 0.26f, 1f), _bubble);
            var bubbleText = Text("Text", bubbleRoot.transform, new Vector3(0, 0, -0.002f), new Vector2(0.56f, 0.22f),
                "Здравствуйте!", _font, new Color(0.1f, 0.1f, 0.12f), 1.2f);
            bubbleGo.AddComponent<Billboard>();
            var bubble = bubbleGo.AddComponent<SpeechBubble>();
            bubble.Configure(bubbleRoot, bubbleText);
            bubbleRoot.SetActive(false);

            // The phone with the order's barcode (T035): held out in the right hand, the screen to the player.
            var phoneRoot = new GameObject("Phone");
            phoneRoot.transform.SetParent(body, false);
            phoneRoot.transform.localPosition = new Vector3(-0.24f, 1.32f, 0.4f); // the player sees it right of the computer, not behind it
            phoneRoot.transform.localRotation = Quaternion.Euler(-12f, 180f, 0f); // its front (-Z) faces the player (+Z of the customer)
            var phoneBody = new GameObject("Body");
            phoneBody.transform.SetParent(phoneRoot.transform, false);
            Primitive(PrimitiveType.Cube, "Case", phoneBody.transform, Vector3.zero, new Vector3(0.08f, 0.155f, 0.01f),
                Lit("PhoneCase", new Color(0.12f, 0.12f, 0.14f), 0.7f));
            Primitive(PrimitiveType.Quad, "Screen", phoneBody.transform, new Vector3(0f, 0.012f, -0.0056f), new Vector3(0.07f, 0.12f, 1f),
                Unlit("PhoneScreen", new Color(0.95f, 0.96f, 0.98f)));
            Primitive(PrimitiveType.Quad, "Barcode", phoneBody.transform, new Vector3(0f, -0.012f, -0.0058f), new Vector3(0.062f, 0.032f, 1f),
                Unlit("Barcode", Color.white, BarcodeTexture()));
            var phoneCaption = Text("Caption", phoneBody.transform, new Vector3(0f, 0.035f, -0.006f), new Vector2(0.064f, 0.04f),
                "КОД ЗАКАЗА", _font, new Color(0.1f, 0.1f, 0.12f), 0.12f);
            // Generous hit box, so the scanner ray catches the phone easily; it exists only while the phone is shown.
            var phoneHit = phoneBody.AddComponent<BoxCollider>();
            phoneHit.size = new Vector3(0.13f, 0.21f, 0.05f);
            var phone = phoneRoot.AddComponent<CustomerPhone>();
            phone.Configure(phoneBody, phoneCaption);
            phoneBody.SetActive(false);

            var customer = root.AddComponent<Customer>();
            customer.Configure(bubble, carry, body, new[] { torso.GetComponent<Renderer>(), armL.GetComponent<Renderer>(), armR.GetComponent<Renderer>() });
            customer.ConfigurePhone(phone);
            // Voice from where the customer stands: 3D sound, heard across a room.
            var voiceSource = root.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 1f;
            voiceSource.minDistance = 0.6f;
            voiceSource.maxDistance = 8f;
            voiceSource.volume = 0.8f;
            voiceSource.dopplerLevel = 0f; // the listener is the head: turning it must not bend the voice
            var voice = root.AddComponent<CustomerVoice>();
            voice.Configure(voiceSource);
            customer.ConfigureVoice(voice);
            // Patience bar above the head (hidden until the customer is at the counter and patience is ticking).
            var barGo = new GameObject("PatienceBar");
            barGo.transform.SetParent(root.transform, false);
            barGo.transform.localPosition = new Vector3(0, 2.08f, 0);
            barGo.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var barRoot = new GameObject("Content");
            barRoot.transform.SetParent(barGo.transform, false);
            barRoot.transform.localScale = new Vector3(0.42f, 0.045f, 1f);
            Primitive(PrimitiveType.Quad, "Background", barRoot.transform, Vector3.zero, Vector3.one, _boardBack);
            var fill = Primitive(PrimitiveType.Quad, "Fill", barRoot.transform, new Vector3(0, 0, -0.002f), new Vector3(1f, 0.7f, 1f),
                Unlit("PatienceFill", Color.white));
            foreach (var quad in barRoot.GetComponentsInChildren<Renderer>()) quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            barGo.AddComponent<Billboard>();
            var bar = barGo.AddComponent<PatienceBar>();
            bar.Configure(barRoot, fill.transform, fill.GetComponent<Renderer>());
            barRoot.SetActive(false);
            customer.ConfigurePatienceBar(bar);

            return SavePrefab(root, "Customer");
        }

        public string Bag()
        {
            var root = new GameObject("ParcelBag");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var size = new Vector3(0.28f, 0.3f, 0.08f);
            root.AddComponent<BoxCollider>().size = size;

            var bagMat = Lit("Bag", new Color(0.96f, 0.96f, 0.93f), 0.5f);
            var bagSide = Lit("BagSide", new Color(0.02f, 0.48f, 0.75f), 0.5f);
            var print = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/ITMO_Bag.png");
            if (print == null) throw new System.IO.FileNotFoundException("The ITMO bag texture is missing.");
            var bagPrint = Unlit("BagPrint", Color.white, print);
            bagPrint.SetFloat("_Cull", 0f);
            bagPrint.SetTextureScale("_BaseMap", new Vector2(-1f, 1f));
            bagPrint.SetTextureOffset("_BaseMap", new Vector2(1f, 0f));
            Primitive(PrimitiveType.Cube, "Body", root.transform, Vector3.zero, size, bagSide);
            Primitive(PrimitiveType.Quad, "PrintFront", root.transform, new Vector3(0f, 0f, -size.z / 2f - 0.001f),
                new Vector3(size.x, size.y, 1f), bagPrint, localRot: Quaternion.Euler(0f, 180f, 0f));
            Primitive(PrimitiveType.Quad, "PrintBack", root.transform, new Vector3(0f, 0f, size.z / 2f + 0.001f),
                new Vector3(size.x, size.y, 1f), bagPrint);
            Primitive(PrimitiveType.Cube, "HandleL", root.transform, new Vector3(-0.06f, size.y / 2f + 0.03f, 0f), new Vector3(0.015f, 0.06f, 0.015f), bagMat);
            Primitive(PrimitiveType.Cube, "HandleR", root.transform, new Vector3(0.06f, size.y / 2f + 0.03f, 0f), new Vector3(0.015f, 0.06f, 0.015f), bagMat);
            Primitive(PrimitiveType.Cube, "HandleTop", root.transform, new Vector3(0f, size.y / 2f + 0.06f, 0f), new Vector3(0.135f, 0.015f, 0.015f), bagMat);
            var grab = root.AddComponent<XRGrabInteractable>();
            grab.useDynamicAttach = true;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = false;
            // Let go anywhere, a bag stays in the room: it does not go back under the dispenser and ride with the counter (T034).
            grab.retainTransformParent = false;

            root.AddComponent<ParcelBag>().Configure(grab, rb);
            return SavePrefab(root, "ParcelBag");
        }

        /// <summary>Invisible plane with a collider so virtual boxes can rest on real tables/floor detected by the headset.</summary>
        /// <summary>T041: one chunk of the room mesh — an invisible collider of the real furniture (no renderer).</summary>
        public string RoomMeshChunk()
        {
            var root = new GameObject("RoomMeshChunk");
            var layer = LayerMask.NameToLayer(RoomMesh.LayerName); // the game's own checks skip the furniture mesh
            if (layer < 0) throw new System.InvalidOperationException("Layer RoomMesh is missing (ProjectSettings/TagManager.asset)");
            root.layer = layer;
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshCollider>();
            return SavePrefab(root, "RoomMeshChunk");
        }

        public string ArPlane()
        {
            var root = new GameObject("ARPlane");
            root.AddComponent<ARPlane>();
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshCollider>();
            root.AddComponent<ARPlaneMeshVisualizer>();
            return SavePrefab(root, "ARPlane");
        }

        /// <summary>Saves the prefab and returns its asset path. Reload it by path once all prefabs are saved:
        /// references returned by SaveAsPrefabAsset can go stale when later prefabs are imported.</summary>
        private static string SavePrefab(GameObject root, string name)
        {
            var path = $"{PrefabsDir}/{name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path, out var success);
            Object.DestroyImmediate(root);
            if (!success) throw new System.InvalidOperationException($"Could not save prefab {path}");
            return path;
        }
    }
}
