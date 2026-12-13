using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Displays large, camera-facing English part callout cards grouped by mechanical/electrical subsystem,
    /// with crisp directional V-arrow leader lines pointing directly to each 3D component whenever the robot
    /// is completely stationary. Fades out immediately on any chassis, motor, striker, or ball motion.
    /// </summary>
    public class MechanismCalloutOverlay : MonoBehaviour
    {
        [Serializable]
        public struct CalloutSpec
        {
            public string groupName;
            public string label;
            public Transform target;
            public Vector3 localOffset;
            public Color accentColor;
        }

        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private MecanumChassisController chassis;
        [SerializeField] private TMP_FontAsset labelFont;
        [SerializeField] private Sprite solidSprite;
        [SerializeField] private Sprite roundedSprite;
        [SerializeField] private CanvasGroup overlayGroup;
        [SerializeField] private CalloutSpec[] callouts;

        [Header("Stillness Detection")]
        [SerializeField] private float stillnessDelaySec = 0.35f;
        [SerializeField] private float fadeInRate = 4.2f;
        [SerializeField] private float fadeOutRate = 9.0f;

        private RectTransform _canvasRt;
        private float _stillTimer;
        private float _alpha;
        private Vector3 _lastRobotPos;
        private Quaternion _lastRobotRot;
        private float _lastCamDeg;
        private float _lastCrankDeg;
        private float _lastStrikerDeg;
        private bool _hasPrevSample;

        private class ItemVisual
        {
            public CalloutSpec spec;
            public GameObject rowRoot;
            public RectTransform rowRt;
            public GameObject lineRoot;
            public RectTransform seg1Rt;
            public RectTransform seg2Rt;
            public RectTransform dotRt;
            public RectTransform arrowRt;
            public Vector2 screenPos;
            public bool valid;
        }

        private class GroupVisual
        {
            public string name;
            public Color accent;
            public GameObject cardRoot;
            public RectTransform cardRt;
            public readonly List<ItemVisual> items = new List<ItemVisual>();
            public Vector2 centroid;
            public int visibleItems;
            public float cardHeight;
            public float cardWidth;
        }

        private readonly List<GroupVisual> _groups = new List<GroupVisual>();
        private readonly List<GroupVisual> _leftGroups = new List<GroupVisual>();
        private readonly List<GroupVisual> _rightGroups = new List<GroupVisual>();
        private readonly List<GroupVisual> _activeGroups = new List<GroupVisual>();
        private Vector3 _lastLayoutCamPos;
        private Quaternion _lastLayoutCamRot;
        private Vector2 _lastLayoutCanvasSize;
        private bool _layoutDirty = true;

        private const float CardWidth = 340f;
        private const float HeaderHeight = 36f;
        private const float RowHeight = 42f;
        private const float CardPadBottom = 8f;
        private const float GroupGap = 24f;

        public bool IsStationary => _stillTimer >= stillnessDelaySec;
        public float CurrentAlpha => _alpha;
        public int ActiveLabelCount { get; private set; }

        public void Bind(
            LauncherMechanism mech,
            MecanumChassisController chas,
            TMP_FontAsset font,
            Sprite solid,
            Sprite rounded,
            CanvasGroup group,
            CalloutSpec[] specs)
        {
            mechanism = mech;
            chassis = chas;
            labelFont = font;
            solidSprite = solid;
            roundedSprite = rounded;
            overlayGroup = group;
            callouts = specs;
        }

        private void Awake()
        {
            _canvasRt = GetComponentInParent<Canvas>()?.GetComponent<RectTransform>();
            if (overlayGroup == null) overlayGroup = GetComponent<CanvasGroup>();
            if (overlayGroup != null)
            {
                overlayGroup.alpha = 0f;
                overlayGroup.interactable = false;
                overlayGroup.blocksRaycasts = false;
            }
            BuildGroupedVisuals();
        }

        private void BuildGroupedVisuals()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            _groups.Clear();

            if (callouts == null || callouts.Length == 0) return;

            var groupMap = new Dictionary<string, GroupVisual>();
            Color cardBg = new Color(0.065f, 0.095f, 0.145f, 0.92f);
            Color rowTint = new Color(1f, 1f, 1f, 0.055f);
            Color lineOutlineCol = new Color(0.04f, 0.06f, 0.10f, 0.92f);

            // Create a back-layer for leader lines so cards always render cleanly on top
            var linesLayer = new GameObject("LeaderLinesLayer").AddComponent<RectTransform>();
            linesLayer.SetParent(transform, false);
            linesLayer.anchorMin = linesLayer.anchorMax = new Vector2(0.5f, 0.5f);
            linesLayer.sizeDelta = Vector2.zero;

            var cardsLayer = new GameObject("SubsystemCardsLayer").AddComponent<RectTransform>();
            cardsLayer.SetParent(transform, false);
            cardsLayer.anchorMin = cardsLayer.anchorMax = new Vector2(0.5f, 0.5f);
            cardsLayer.sizeDelta = Vector2.zero;

            for (int i = 0; i < callouts.Length; i++)
            {
                var spec = callouts[i];
                string gName = string.IsNullOrEmpty(spec.groupName) ? "SYSTEM" : spec.groupName;
                if (!groupMap.TryGetValue(gName, out GroupVisual gv))
                {
                    var cardGo = new GameObject($"GroupCard_{gName}");
                    cardGo.transform.SetParent(cardsLayer, false);
                    var cardRt = cardGo.AddComponent<RectTransform>();
                    cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                    cardRt.pivot = new Vector2(0.5f, 1f);
                    cardRt.sizeDelta = new Vector2(CardWidth, HeaderHeight + CardPadBottom);

                    var cardImg = cardGo.AddComponent<Image>();
                    cardImg.sprite = roundedSprite != null ? roundedSprite : solidSprite;
                    cardImg.type = roundedSprite != null ? Image.Type.Sliced : Image.Type.Simple;
                    cardImg.color = cardBg;
                    cardImg.raycastTarget = false;

                    var outline = cardGo.AddComponent<Outline>();
                    outline.effectColor = new Color(spec.accentColor.r, spec.accentColor.g, spec.accentColor.b, 0.80f);
                    outline.effectDistance = new Vector2(1.6f, -1.6f);

                    // Colored subsystem header strip
                    var hdrGo = new GameObject("HeaderStrip");
                    hdrGo.transform.SetParent(cardRt, false);
                    var hdrRt = hdrGo.AddComponent<RectTransform>();
                    hdrRt.anchorMin = new Vector2(0f, 1f);
                    hdrRt.anchorMax = new Vector2(1f, 1f);
                    hdrRt.pivot = new Vector2(0.5f, 1f);
                    hdrRt.anchoredPosition = Vector2.zero;
                    hdrRt.sizeDelta = new Vector2(0f, HeaderHeight);
                    var hdrImg = hdrGo.AddComponent<Image>();
                    hdrImg.sprite = solidSprite;
                    hdrImg.color = new Color(spec.accentColor.r, spec.accentColor.g, spec.accentColor.b, 0.24f);
                    hdrImg.raycastTarget = false;

                    // Left accent bar in header
                    var hdrBar = new GameObject("HeaderAccent");
                    hdrBar.transform.SetParent(hdrRt, false);
                    var hbRt = hdrBar.AddComponent<RectTransform>();
                    hbRt.anchorMin = new Vector2(0f, 0f);
                    hbRt.anchorMax = new Vector2(0f, 1f);
                    hbRt.pivot = new Vector2(0f, 0.5f);
                    hbRt.anchoredPosition = Vector2.zero;
                    hbRt.sizeDelta = new Vector2(6f, 0f);
                    var hbImg = hdrBar.AddComponent<Image>();
                    hbImg.sprite = solidSprite;
                    hbImg.color = spec.accentColor;
                    hbImg.raycastTarget = false;

                    // Header title text
                    var hdrTxtGo = new GameObject("HeaderTitle");
                    hdrTxtGo.transform.SetParent(hdrRt, false);
                    var htRt = hdrTxtGo.AddComponent<RectTransform>();
                    htRt.anchorMin = Vector2.zero;
                    htRt.anchorMax = Vector2.one;
                    htRt.offsetMin = new Vector2(16f, 0f);
                    htRt.offsetMax = new Vector2(-10f, 0f);
                    var hdrTmp = hdrTxtGo.AddComponent<TextMeshProUGUI>();
                    if (labelFont != null) hdrTmp.font = labelFont;
                    hdrTmp.text = gName;
                    hdrTmp.fontSize = 16.5f;
                    hdrTmp.fontStyle = FontStyles.Bold;
                    hdrTmp.color = Color.Lerp(spec.accentColor, Color.white, 0.42f);
                    hdrTmp.alignment = TextAlignmentOptions.MidlineLeft;
                    hdrTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    hdrTmp.raycastTarget = false;

                    gv = new GroupVisual
                    {
                        name = gName,
                        accent = spec.accentColor,
                        cardRoot = cardGo,
                        cardRt = cardRt,
                        cardWidth = CardWidth
                    };
                    groupMap[gName] = gv;
                    _groups.Add(gv);
                }

                // Part row inside subsystem card
                var rowGo = new GameObject($"Row_{i}");
                rowGo.transform.SetParent(gv.cardRt, false);
                var rowRt = rowGo.AddComponent<RectTransform>();
                rowRt.anchorMin = new Vector2(0f, 1f);
                rowRt.anchorMax = new Vector2(1f, 1f);
                rowRt.pivot = new Vector2(0.5f, 1f);
                rowRt.sizeDelta = new Vector2(-14f, RowHeight - 4f);
                var rowImg = rowGo.AddComponent<Image>();
                rowImg.sprite = solidSprite;
                rowImg.color = rowTint;
                rowImg.raycastTarget = false;

                // Small colored indicator dot on left of row
                var bulletGo = new GameObject("Bullet");
                bulletGo.transform.SetParent(rowRt, false);
                var bRt = bulletGo.AddComponent<RectTransform>();
                bRt.anchorMin = bRt.anchorMax = new Vector2(0f, 0.5f);
                bRt.pivot = new Vector2(0f, 0.5f);
                bRt.anchoredPosition = new Vector2(10f, 0f);
                bRt.sizeDelta = new Vector2(8f, 8f);
                var bImg = bulletGo.AddComponent<Image>();
                bImg.sprite = roundedSprite != null ? roundedSprite : solidSprite;
                bImg.color = spec.accentColor;
                bImg.raycastTarget = false;

                // Large bold English part name
                var txtGo = new GameObject("PartLabel");
                txtGo.transform.SetParent(rowRt, false);
                var tRt = txtGo.AddComponent<RectTransform>();
                tRt.anchorMin = Vector2.zero;
                tRt.anchorMax = Vector2.one;
                tRt.offsetMin = new Vector2(26f, 0f);
                tRt.offsetMax = new Vector2(-10f, 0f);
                var tmp = txtGo.AddComponent<TextMeshProUGUI>();
                if (labelFont != null) tmp.font = labelFont;
                tmp.text = spec.label;
                tmp.fontSize = 20.5f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.color = new Color(0.96f, 0.98f, 1.0f, 1f);
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.raycastTarget = false;

                // High-contrast color-coded leader line + V-arrowhead in back layer (dark outline pops over bright checkerboard!)
                var lineHolder = new GameObject($"Line_{i}");
                lineHolder.transform.SetParent(linesLayer, false);
                var lhRt = lineHolder.AddComponent<RectTransform>();
                lhRt.anchorMin = lhRt.anchorMax = new Vector2(0.5f, 0.5f);
                lhRt.sizeDelta = Vector2.zero;

                Color lineColor = Color.Lerp(spec.accentColor, Color.white, 0.12f);
                var seg1Rt = CreateLineRect("Seg1", lhRt, lineColor, lineOutlineCol);
                var seg2Rt = CreateLineRect("Seg2", lhRt, lineColor, lineOutlineCol);

                // Crisp high-contrast V-shaped directional arrowhead
                var arrowGo = new GameObject("ArrowHead");
                arrowGo.transform.SetParent(lhRt, false);
                var arrowRt = arrowGo.AddComponent<RectTransform>();
                arrowRt.sizeDelta = Vector2.zero;
                CreateArrowBarb("BarbA", arrowRt, lineColor, lineOutlineCol, +28f);
                CreateArrowBarb("BarbB", arrowRt, lineColor, lineOutlineCol, -28f);

                // High-contrast anchor dot (dark rim + vivid colored core) right on the 3D part
                var dotGo = new GameObject("AnchorDot");
                dotGo.transform.SetParent(lhRt, false);
                var dotRt = dotGo.AddComponent<RectTransform>();
                dotRt.sizeDelta = new Vector2(12f, 12f);
                var dotImg = dotGo.AddComponent<Image>();
                dotImg.sprite = roundedSprite != null ? roundedSprite : solidSprite;
                dotImg.color = lineColor;
                dotImg.raycastTarget = false;
                var dotOut = dotGo.AddComponent<Outline>();
                dotOut.effectColor = lineOutlineCol;
                dotOut.effectDistance = new Vector2(1.5f, -1.5f);

                gv.items.Add(new ItemVisual
                {
                    spec = spec,
                    rowRoot = rowGo,
                    rowRt = rowRt,
                    lineRoot = lineHolder,
                    seg1Rt = seg1Rt,
                    seg2Rt = seg2Rt,
                    dotRt = dotRt,
                    arrowRt = arrowRt
                });
            }
        }

        private void CreateArrowBarb(string name, Transform parent, Color col, Color outlineCol, float angleDeg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(16f, 3.4f);
            rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            var img = go.AddComponent<Image>();
            img.sprite = solidSprite;
            img.color = col;
            img.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = outlineCol;
            outline.effectDistance = new Vector2(1.4f, -1.4f);
        }

        private RectTransform CreateLineRect(string name, Transform parent, Color col, Color outlineCol)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(10f, 3.2f);
            var img = go.AddComponent<Image>();
            img.sprite = solidSprite;
            img.color = col;
            img.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = outlineCol;
            outline.effectDistance = new Vector2(1.4f, -1.4f);
            return rt;
        }

        private void LateUpdate()
        {
            if (overlayGroup == null || _groups.Count == 0) return;

            float dt = Time.unscaledDeltaTime;
            bool stationaryNow = EvaluateCompletelyStationary();

            if (stationaryNow)
                _stillTimer += dt;
            else
                _stillTimer = 0f;

            float targetAlpha = IsStationary ? 1f : 0f;
            float rate = targetAlpha > _alpha ? fadeInRate : fadeOutRate;
            _alpha = Mathf.MoveTowards(_alpha, targetAlpha, rate * dt);
            overlayGroup.alpha = _alpha;

            if (_alpha <= 0.005f)
            {
                ActiveLabelCount = 0;
                _layoutDirty = true;
                return;
            }

            Camera cam = Camera.main;
            if (cam != null && _canvasRt != null)
            {
                Vector3 cPos = cam.transform.position;
                Quaternion cRot = cam.transform.rotation;
                Vector2 cSize = _canvasRt.rect.size;
                bool viewChanged = _layoutDirty
                    || (cPos - _lastLayoutCamPos).sqrMagnitude > 1e-6f
                    || Quaternion.Angle(cRot, _lastLayoutCamRot) > 0.01f
                    || (cSize - _lastLayoutCanvasSize).sqrMagnitude > 0.25f;

                if (viewChanged)
                {
                    _lastLayoutCamPos = cPos;
                    _lastLayoutCamRot = cRot;
                    _lastLayoutCanvasSize = cSize;
                    _layoutDirty = false;
                    UpdateGroupedLayout();
                }
            }
        }

        private bool EvaluateCompletelyStationary()
        {
            if (chassis == null || mechanism == null) return false;

            if (chassis.VelocityWorld.sqrMagnitude > 0.0004f) return false;
            if (Mathf.Abs(chassis.RpmFL) > 0.5f || Mathf.Abs(chassis.RpmFR) > 0.5f
                || Mathf.Abs(chassis.RpmRL) > 0.5f || Mathf.Abs(chassis.RpmRR) > 0.5f)
                return false;

            if (Mathf.Abs(mechanism.LowerMotorRpm) > 0.5f || Mathf.Abs(mechanism.UpperMotorRpm) > 0.5f) return false;
            if (mechanism.CamEngaged || mechanism.DefenseOscillating || mechanism.ContinuousFireEnabled) return false;
            if (mechanism.IsReloading || mechanism.HasActiveFlyingBall) return false;
            if (Mathf.Abs(mechanism.StrikerAlphaDeg) > 0.6f) return false;

            Vector3 curPos = chassis.transform.position;
            Quaternion curRot = chassis.transform.rotation;
            float curCam = mechanism.CamAngleDeg;
            float curCrank = mechanism.UpperCrankAngleDeg;
            float curStriker = mechanism.StrikerAlphaDeg;

            bool moved = false;
            if (_hasPrevSample)
            {
                if ((curPos - _lastRobotPos).sqrMagnitude > 1e-6f) moved = true;
                if (Quaternion.Angle(curRot, _lastRobotRot) > 0.02f) moved = true;
                if (Mathf.Abs(Mathf.DeltaAngle(curCam, _lastCamDeg)) > 0.05f) moved = true;
                if (Mathf.Abs(Mathf.DeltaAngle(curCrank, _lastCrankDeg)) > 0.05f) moved = true;
                if (Mathf.Abs(curStriker - _lastStrikerDeg) > 0.05f) moved = true;
            }

            _lastRobotPos = curPos;
            _lastRobotRot = curRot;
            _lastCamDeg = curCam;
            _lastCrankDeg = curCrank;
            _lastStrikerDeg = curStriker;
            _hasPrevSample = true;

            return !moved;
        }

        private void UpdateGroupedLayout()
        {
            Camera cam = Camera.main;
            if (cam == null || _canvasRt == null) return;

            Vector2 canvasSize = _canvasRt.rect.size;
            float halfW = canvasSize.x * 0.5f;
            float halfH = canvasSize.y * 0.5f;

            _leftGroups.Clear();
            _rightGroups.Clear();
            _activeGroups.Clear();

            int totalVisible = 0;

            for (int g = 0; g < _groups.Count; g++)
            {
                var gv = _groups[g];
                gv.visibleItems = 0;
                Vector2 sum = Vector2.zero;

                for (int i = 0; i < gv.items.Count; i++)
                {
                    var it = gv.items[i];
                    if (it.spec.target == null || !it.spec.target.gameObject.activeInHierarchy)
                    {
                        it.valid = false;
                        it.rowRoot.SetActive(false);
                        it.lineRoot.SetActive(false);
                        continue;
                    }

                    Vector3 worldPos = it.spec.target.TransformPoint(it.spec.localOffset);
                    Vector3 sp = cam.WorldToScreenPoint(worldPos);
                    if (sp.z <= 0.1f)
                    {
                        it.valid = false;
                        it.rowRoot.SetActive(false);
                        it.lineRoot.SetActive(false);
                        continue;
                    }

                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, sp, null, out Vector2 pt);
                    if (Mathf.Abs(pt.x) > halfW - 10f || Mathf.Abs(pt.y) > halfH - 10f)
                    {
                        it.valid = false;
                        it.rowRoot.SetActive(false);
                        it.lineRoot.SetActive(false);
                        continue;
                    }

                    it.valid = true;
                    it.screenPos = pt;
                    it.rowRoot.SetActive(true);
                    it.lineRoot.SetActive(true);
                    sum += pt;
                    gv.visibleItems++;
                    totalVisible++;
                }

                if (gv.visibleItems > 0)
                {
                    gv.cardRoot.SetActive(true);
                    gv.centroid = sum / gv.visibleItems;
                    gv.cardHeight = HeaderHeight + gv.visibleItems * RowHeight + CardPadBottom;
                    gv.cardRt.sizeDelta = new Vector2(gv.cardWidth, gv.cardHeight);
                    _activeGroups.Add(gv);
                }
                else
                {
                    gv.cardRoot.SetActive(false);
                }
            }

            ActiveLabelCount = totalVisible;
            if (_activeGroups.Count == 0) return;

            // Assign the leftmost half of subsystem groups to Left column, rightmost half to Right column!
            _activeGroups.Sort((a, b) => a.centroid.x.CompareTo(b.centroid.x));
            int leftCount = _activeGroups.Count / 2;
            for (int i = 0; i < _activeGroups.Count; i++)
            {
                if (i < leftCount) _leftGroups.Add(_activeGroups[i]);
                else _rightGroups.Add(_activeGroups[i]);
            }

            float leftCenterX = -halfW + CardWidth * 0.5f + 34f;
            float rightCenterX = halfW - CardWidth * 0.5f - 34f;

            LayoutGroupColumn(_leftGroups, isLeft: true, leftCenterX, halfH - 54f, -halfH + 38f);
            LayoutGroupColumn(_rightGroups, isLeft: false, rightCenterX, halfH - 84f, -halfH + 38f);
        }

        private void LayoutGroupColumn(List<GroupVisual> cols, bool isLeft, float centerX, float topLimit, float botLimit)
        {
            if (cols.Count == 0) return;

            // Sort subsystem groups top-to-bottom by their 3D centroid screen Y
            cols.Sort((a, b) => b.centroid.y.CompareTo(a.centroid.y));

            float totalH = 0f;
            for (int i = 0; i < cols.Count; i++)
                totalH += cols[i].cardHeight + (i > 0 ? GroupGap : 0f);

            // Center column vertically within available height, biased toward centroids
            float midY = (topLimit + botLimit) * 0.5f;
            float curTopY = Mathf.Min(topLimit, midY + totalH * 0.5f);

            for (int g = 0; g < cols.Count; g++)
            {
                var gv = cols[g];
                gv.cardRt.anchoredPosition = new Vector2(centerX, curTopY);

                // Sort visible items inside this subsystem group top-to-bottom by screen Y so lines never cross!
                var vis = new List<ItemVisual>();
                for (int i = 0; i < gv.items.Count; i++)
                    if (gv.items[i].valid) vis.Add(gv.items[i]);
                vis.Sort((a, b) => b.screenPos.y.CompareTo(a.screenPos.y));

                for (int i = 0; i < vis.Count; i++)
                {
                    var it = vis[i];
                    float localRowTopY = -(HeaderHeight + 4f + i * RowHeight);
                    it.rowRt.anchoredPosition = new Vector2(0f, localRowTopY);

                    float rowCenterY = curTopY + localRowTopY - (RowHeight - 4f) * 0.5f;
                    float cardEdgeX = isLeft ? (centerX + gv.cardWidth * 0.5f) : (centerX - gv.cardWidth * 0.5f);
                    Vector2 attachPt = new Vector2(cardEdgeX, rowCenterY);
                    Vector2 elbowPt = new Vector2(isLeft ? (cardEdgeX + 32f) : (cardEdgeX - 32f), rowCenterY);

                    it.dotRt.anchoredPosition = it.screenPos;
                    PositionSegment(it.seg1Rt, it.screenPos, elbowPt);
                    PositionSegment(it.seg2Rt, elbowPt, attachPt);

                    Vector2 dirToTarget = it.screenPos - elbowPt;
                    float segLen = dirToTarget.magnitude;
                    if (segLen > 1f)
                    {
                        dirToTarget /= segLen;
                        float ang = Mathf.Atan2(dirToTarget.y, dirToTarget.x) * Mathf.Rad2Deg;
                        it.arrowRt.anchoredPosition = it.screenPos - dirToTarget * 4f;
                        it.arrowRt.localRotation = Quaternion.Euler(0f, 0f, ang);
                    }
                    else
                    {
                        it.arrowRt.anchoredPosition = it.screenPos;
                    }
                }

                curTopY -= (gv.cardHeight + GroupGap);
            }
        }

        private static void PositionSegment(RectTransform rt, Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            float len = d.magnitude;
            rt.anchoredPosition = from;
            rt.sizeDelta = new Vector2(len, 3.2f);
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            rt.localRotation = Quaternion.Euler(0f, 0f, ang);
        }
    }
}
