using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace StarterAssets
{
    public class TouchscreenInput : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Move joystick magnitude is in [-1;1] range, this multiply it before sending it to move event")]
        public float MoveMagnitudeMultiplier = 1.0f;
        [Tooltip("Look magnitude multiplier")]
        public float LookMagnitudeMultiplier = 1.0f;
        [Tooltip("Sensitivity multiplier for touch swipe look on the right half of the screen")]
        [Range(0.1f, 3.0f)]
        public float TouchSensitivity = 1.0f;
        public bool InvertLookY;
        [Tooltip("Force touch controls to show on desktop platforms (e.g. for testing in editor)")]
        public bool forceShowTouchControls = false;

        [Header("Events")]
        public UnityEvent<Vector2> MoveEvent;
        public UnityEvent<Vector2> LookEvent;
        public UnityEvent<bool> JumpEvent;
        public UnityEvent<bool> SprintEvent;

        // Flashlight cross-assembly bridge
        public static event Action OnFlashlightToggleRequested;
        public static bool IsFlashlightOn { get; private set; } = true;
        public static event Action<bool> OnFlashlightStateChanged;

        // Touch swipe look active flag (queried by FirstPersonController / ThirdPersonController)
        public static bool IsTouchLookActive { get; private set; }

        public static void SetFlashlightState(bool on)
        {
            IsFlashlightOn = on;
            OnFlashlightStateChanged?.Invoke(on);
        }

        // Global sensitivity cross-assembly bridge
        public static event Action<float> OnSensitivityMultiplierChanged;
        public static void SetGlobalSensitivity(float val)
        {
            OnSensitivityMultiplierChanged?.Invoke(val);
        }

        private UIDocument m_Document;
        private VirtualJoystick m_MoveJoystick;
        private VirtualJoystick m_LookJoystick;

        private int m_ActiveLookPointerId = -1;
        private Vector2 m_LastLookPointerPos;
        private Vector2 m_AccumulatedLookDelta;
        private bool m_HasLookDelta;

        private VisualElement m_JoystickElement;
        private VisualElement m_SprintButton;
        private VisualElement m_FlashlightButton;
        private VisualElement m_JumpButton;

        private Rect m_AppliedSafeArea;
        private int m_AppliedScreenWidth;
        private int m_AppliedScreenHeight;

        public static TouchscreenInput Instance { get; private set; }

        public void SetVisible(bool visible)
        {
            if (m_Document != null && m_Document.rootVisualElement != null)
            {
                m_Document.rootVisualElement.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void Awake()
        {
            Instance = this;
            m_Document = GetComponent<UIDocument>();

            // Determine if touch controls should be active based on platform or manual test override
            bool isTouchPlatform = PlatformUtils.IsMobile || forceShowTouchControls;
            if (!isTouchPlatform)
            {
                if (m_Document != null && m_Document.rootVisualElement != null)
                {
                    m_Document.rootVisualElement.style.display = DisplayStyle.None;
                }
                enabled = false;
                return;
            }

            TouchSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("backrooms.sensitivity", 1f), 0.1f, 2f);

            var root = m_Document.rootVisualElement;
            if (root != null)
            {
                root.style.position = Position.Absolute;
                root.style.left = 0f;
                root.style.right = 0f;
                root.style.top = 0f;
                root.style.bottom = 0f;
            }
        }

        private void Start()
        {
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            if (root == null) return;

            m_JoystickElement = root.Q<VisualElement>("JoystickMove");
            if (m_JoystickElement != null)
            {
                m_MoveJoystick = new VirtualJoystick(m_JoystickElement);
                m_MoveJoystick.JoystickEvent.AddListener(mov =>
                {
                    MoveEvent?.Invoke(mov * MoveMagnitudeMultiplier);
                });
            }

            var touchLookZone = root.Q<VisualElement>("TouchLookZone");
            if (touchLookZone != null)
            {
                SetupTouchLookZone(touchLookZone);
            }
            else
            {
                var joystickLook = root.Q<VisualElement>("JoystickLook");
                if (joystickLook != null)
                {
                    m_LookJoystick = new VirtualJoystick(joystickLook);
                    m_LookJoystick.JoystickEvent.AddListener(mov =>
                    {
                        if (InvertLookY)
                            mov.y *= -1;

                        LookEvent?.Invoke(mov * LookMagnitudeMultiplier);
                    });
                }
            }

            m_JumpButton = root.Q<VisualElement>("ButtonJump");
            if (m_JumpButton != null)
            {
                m_JumpButton.RegisterCallback<PointerDownEvent>(evt =>
                {
                    m_JumpButton.CapturePointer(evt.pointerId);
                    JumpEvent?.Invoke(true);
                });
                m_JumpButton.RegisterCallback<PointerUpEvent>(evt =>
                {
                    if (m_JumpButton.HasPointerCapture(evt.pointerId))
                        m_JumpButton.ReleasePointer(evt.pointerId);
                    JumpEvent?.Invoke(false);
                });
                m_JumpButton.RegisterCallback<PointerCancelEvent>(evt =>
                {
                    if (m_JumpButton.HasPointerCapture(evt.pointerId))
                        m_JumpButton.ReleasePointer(evt.pointerId);
                    JumpEvent?.Invoke(false);
                });
                m_JumpButton.RegisterCallback<PointerCaptureOutEvent>(evt =>
                {
                    JumpEvent?.Invoke(false);
                });
            }

            m_SprintButton = root.Q<VisualElement>("ButtonSprint");
            if (m_SprintButton != null)
            {
                m_SprintButton.RegisterCallback<PointerDownEvent>(evt =>
                {
                    m_SprintButton.CapturePointer(evt.pointerId);
                    SprintEvent?.Invoke(true);
                });
                m_SprintButton.RegisterCallback<PointerUpEvent>(evt =>
                {
                    if (m_SprintButton.HasPointerCapture(evt.pointerId))
                        m_SprintButton.ReleasePointer(evt.pointerId);
                    SprintEvent?.Invoke(false);
                });
                m_SprintButton.RegisterCallback<PointerCancelEvent>(evt =>
                {
                    if (m_SprintButton.HasPointerCapture(evt.pointerId))
                        m_SprintButton.ReleasePointer(evt.pointerId);
                    SprintEvent?.Invoke(false);
                });
                m_SprintButton.RegisterCallback<PointerCaptureOutEvent>(evt =>
                {
                    SprintEvent?.Invoke(false);
                });
            }

            var flashlightButton = root.Q<VisualElement>("ButtonFlashlight");
            if (flashlightButton != null)
            {
                SetupFlashlightButton(flashlightButton);
            }

            UpdateSafeArea();
        }

        private void UpdateSafeArea()
        {
            if (m_Document == null) return;
            var root = m_Document.rootVisualElement;
            if (root == null) return;

            float panelWidth = root.resolvedStyle.width;
            float panelHeight = root.resolvedStyle.height;
            if (float.IsNaN(panelWidth) || float.IsNaN(panelHeight) || panelWidth <= 0f || panelHeight <= 0f)
                return;

            Rect safeArea = Screen.safeArea;
            if (safeArea.width <= 0f || safeArea.height <= 0f)
                safeArea = new Rect(0f, 0f, Screen.width, Screen.height);

            if (safeArea == m_AppliedSafeArea &&
                Screen.width == m_AppliedScreenWidth &&
                Screen.height == m_AppliedScreenHeight)
                return;

            m_AppliedSafeArea = safeArea;
            m_AppliedScreenWidth = Screen.width;
            m_AppliedScreenHeight = Screen.height;

            float toPanelX = panelWidth / Mathf.Max(1f, Screen.width);
            float toPanelY = panelHeight / Mathf.Max(1f, Screen.height);

            float insetLeft = Mathf.Max(0f, safeArea.xMin * toPanelX);
            float insetRight = Mathf.Max(0f, (Screen.width - safeArea.xMax) * toPanelX);
            float insetBottom = Mathf.Max(0f, safeArea.yMin * toPanelY);

            root.style.position = Position.Absolute;
            root.style.left = 0f;
            root.style.right = 0f;
            root.style.top = 0f;
            root.style.bottom = 0f;

            if (m_JoystickElement != null)
            {
                m_JoystickElement.style.left = 30f + insetLeft;
                m_JoystickElement.style.bottom = 20f + insetBottom;
            }

            if (m_SprintButton != null)
            {
                m_SprintButton.style.right = 40f + insetRight;
                m_SprintButton.style.bottom = 30f + insetBottom;
            }

            if (m_FlashlightButton != null)
            {
                m_FlashlightButton.style.right = 40f + insetRight;
                m_FlashlightButton.style.bottom = 160f + insetBottom;
            }

            if (m_JumpButton != null)
            {
                m_JumpButton.style.right = 40f + insetRight;
                m_JumpButton.style.bottom = 285f + insetBottom;
            }
        }

        private void OnEnable()
        {
            OnFlashlightStateChanged += UpdateFlashlightVisual;
            UpdateFlashlightVisual(IsFlashlightOn);
            OnSensitivityMultiplierChanged += HandleSensitivityChanged;
        }

        private void OnDisable()
        {
            OnFlashlightStateChanged -= UpdateFlashlightVisual;
            OnSensitivityMultiplierChanged -= HandleSensitivityChanged;
            ResetLookTouch();
        }

        private void HandleSensitivityChanged(float val)
        {
            TouchSensitivity = Mathf.Clamp(val, 0.1f, 2f);
        }

        private void SetupFlashlightButton(VisualElement btn)
        {
            m_FlashlightButton = btn;
            btn.RegisterCallback<PointerDownEvent>(evt =>
            {
                OnFlashlightToggleRequested?.Invoke();
            });
            UpdateFlashlightVisual(IsFlashlightOn);
        }

        private void UpdateFlashlightVisual(bool isOn)
        {
            if (m_FlashlightButton == null) return;

            if (isOn)
            {
                m_FlashlightButton.style.backgroundColor = new StyleColor(new Color(0.95f, 0.90f, 0.50f, 0.28f));
                m_FlashlightButton.style.borderTopColor = new StyleColor(new Color(0.95f, 0.90f, 0.50f, 0.8f));
                m_FlashlightButton.style.borderRightColor = new StyleColor(new Color(0.95f, 0.90f, 0.50f, 0.8f));
                m_FlashlightButton.style.borderBottomColor = new StyleColor(new Color(0.95f, 0.90f, 0.50f, 0.8f));
                m_FlashlightButton.style.borderLeftColor = new StyleColor(new Color(0.95f, 0.90f, 0.50f, 0.8f));
                m_FlashlightButton.style.borderTopWidth = 2f;
                m_FlashlightButton.style.borderRightWidth = 2f;
                m_FlashlightButton.style.borderBottomWidth = 2f;
                m_FlashlightButton.style.borderLeftWidth = 2f;
            }
            else
            {
                m_FlashlightButton.style.backgroundColor = new StyleColor(new Color(0f, 0f, 0f, 0f));
                m_FlashlightButton.style.borderTopWidth = 0f;
                m_FlashlightButton.style.borderRightWidth = 0f;
                m_FlashlightButton.style.borderBottomWidth = 0f;
                m_FlashlightButton.style.borderLeftWidth = 0f;
            }
        }

        private void SetupTouchLookZone(VisualElement zone)
        {
            zone.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (m_ActiveLookPointerId != -1) return;
                m_ActiveLookPointerId = evt.pointerId;
                m_LastLookPointerPos = evt.position;
                m_AccumulatedLookDelta = Vector2.zero;
                m_HasLookDelta = false;
                IsTouchLookActive = true;
                zone.CapturePointer(evt.pointerId);
            });

            zone.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != m_ActiveLookPointerId) return;

                Vector2 currentPos = evt.position;
                Vector2 delta = currentPos - m_LastLookPointerPos;
                m_LastLookPointerPos = currentPos;

                m_AccumulatedLookDelta += delta;
                m_HasLookDelta = true;
            });

            zone.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId == m_ActiveLookPointerId)
                {
                    zone.ReleasePointer(evt.pointerId);
                    ResetLookTouch();
                }
            });

            zone.RegisterCallback<PointerCancelEvent>(evt =>
            {
                if (evt.pointerId == m_ActiveLookPointerId)
                {
                    zone.ReleasePointer(evt.pointerId);
                    ResetLookTouch();
                }
            });

            zone.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (evt.pointerId == m_ActiveLookPointerId)
                {
                    ResetLookTouch();
                }
            });
        }

        private void ResetLookTouch()
        {
            m_ActiveLookPointerId = -1;
            m_AccumulatedLookDelta = Vector2.zero;
            m_HasLookDelta = false;
            IsTouchLookActive = false;
            LookEvent?.Invoke(Vector2.zero);
        }

        private void Update()
        {
            UpdateSafeArea();

            if (m_ActiveLookPointerId != -1)
            {
                if (m_HasLookDelta)
                {
                    // Direct swipe delta: degrees proportional to pixels dragged (sensitivity is cleanly handled by FirstPersonController)
                    float lookX = m_AccumulatedLookDelta.x * 0.12f;
                    float lookY = -m_AccumulatedLookDelta.y * 0.12f;

                    if (InvertLookY)
                        lookY = -lookY;

                    LookEvent?.Invoke(new Vector2(lookX, lookY) * LookMagnitudeMultiplier);
                    m_AccumulatedLookDelta = Vector2.zero;
                    m_HasLookDelta = false;
                }
                else
                {
                    LookEvent?.Invoke(Vector2.zero);
                }
            }
        }
    }

    public class VirtualJoystick
    {
        public VisualElement BaseElement;
        public VisualElement Thumbstick;

        public UnityEvent<Vector2> JoystickEvent = new();

        public VirtualJoystick(VisualElement root)
        {
            BaseElement = root;
            Thumbstick = root.Q<VisualElement>("JoystickHandle");

            BaseElement.RegisterCallback<PointerDownEvent>(HandlePress);
            BaseElement.RegisterCallback<PointerMoveEvent>(HandleDrag);
            BaseElement.RegisterCallback<PointerUpEvent>(HandleRelease);
            BaseElement.RegisterCallback<PointerCancelEvent>(HandleCancel);
            BaseElement.RegisterCallback<PointerCaptureOutEvent>(HandleCaptureOut);
        }

        void HandlePress(PointerDownEvent evt)
        {
            BaseElement.CapturePointer(evt.pointerId);
        }

        void HandleRelease(PointerUpEvent evt)
        {
            if (BaseElement.HasPointerCapture(evt.pointerId))
                BaseElement.ReleasePointer(evt.pointerId);

            ResetHandle();
        }

        void HandleCancel(PointerCancelEvent evt)
        {
            if (BaseElement.HasPointerCapture(evt.pointerId))
                BaseElement.ReleasePointer(evt.pointerId);

            ResetHandle();
        }

        void HandleCaptureOut(PointerCaptureOutEvent evt)
        {
            ResetHandle();
        }

        void ResetHandle()
        {
            Thumbstick.style.left = Length.Percent(50);
            Thumbstick.style.top = Length.Percent(50);
            JoystickEvent.Invoke(Vector2.zero);
        }

        void HandleDrag(PointerMoveEvent evt)
        {
            if (!BaseElement.HasPointerCapture(evt.pointerId)) return;

            var width = BaseElement.contentRect.width;
            var center = new Vector3(width / 2, width / 2);
            var centerToPosition = evt.localPosition - center;

            if (centerToPosition.magnitude > width / 2)
            {
                centerToPosition = centerToPosition.normalized * width / 2;
            }

            var newPos = center + centerToPosition;

            Thumbstick.style.left = newPos.x;
            Thumbstick.style.top = newPos.y;

            centerToPosition /= (width / 2);
            //we invert y as the y of UI goes down, but pushing the joystick up is expected to give a positive y value
            centerToPosition.y *= -1;

            JoystickEvent.Invoke(centerToPosition);
        }
    }
}
