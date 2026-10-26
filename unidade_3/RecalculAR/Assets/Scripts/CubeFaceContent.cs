using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Vuforia;

/// <summary>Shows the content assigned to the physical upper face of a Vuforia cuboid.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MultiTargetBehaviour))]
public sealed class CubeFaceContent : MonoBehaviour
{
    // These are Vuforia's face directions AFTER conversion to Unity coordinates.
    public enum Face { Back, Front, Left, Right, Top, Bottom }

    [Serializable]
    public sealed class FaceContent
    {
        public Face face;
        [Tooltip("Scene object below Cubo. Leave empty for a face with no content.")]
        public GameObject content;
    }

    [Header("Content for each face")]
    [SerializeField] private FaceContent[] faces = {
        new FaceContent { face = Face.Back },
        new FaceContent { face = Face.Front },
        new FaceContent { face = Face.Left },
        new FaceContent { face = Face.Right },
        new FaceContent { face = Face.Top },
        new FaceContent { face = Face.Bottom }
    };

    [Header("Physical up direction")]
    [Tooltip("Rear-facing AR camera used to convert the phone gravity sensor into scene coordinates.")]
    [SerializeField] private Camera arCamera;
    [Tooltip("Optional horizontal Image Target. Used before the approximate camera fallback when tracked.")]
    [SerializeField] private ObserverBehaviour horizontalReference;
    [SerializeField] private bool usePhoneGravity = true;

    [Header("Webcam fallback without Tapete")]
    [Tooltip("Use the camera as an approximate up reference when neither gravity nor a tracked horizontal target is available.")]
    [SerializeField] private bool allowCameraFallback = true;
    [Tooltip("Degrees the webcam points downward. Use 0 for a level camera, or 30 if it points down by 30 degrees.")]
    [Range(-90f, 90f)]
    [SerializeField] private float fallbackCameraDownwardTilt = 0f;

    [Header("Stability")]
    [Range(0.58f, 1f)]
    [SerializeField] private float minimumAlignment = 0.75f;
    [Min(0f)]
    [SerializeField] private float stableSeconds = 0.2f;
    [Range(0f, 0.3f)]
    [SerializeField] private float switchMargin = 0.08f;

    public Face? CurrentFace => currentFace < 0 ? (Face?)null : (Face)currentFace;
    private MultiTargetBehaviour observer;
    private int currentFace = -1;
    private int pendingFace = -2;
    private float pendingSince;
    private GravitySensor gravitySensor;
    private bool enabledSensor;

    private void Awake()
    {
        observer = GetComponent<MultiTargetBehaviour>();
        if (!arCamera) arCamera = Camera.main;
        SetContent(-1);
    }

    private void OnEnable()
    {
        observer = GetComponent<MultiTargetBehaviour>();
        observer.OnTargetStatusChanged += OnTrackingChanged;
        if (usePhoneGravity && GravitySensor.current != null)
        {
            gravitySensor = GravitySensor.current;
            enabledSensor = !gravitySensor.enabled;
            if (enabledSensor) InputSystem.EnableDevice(gravitySensor);
        }
        ResetContent();
    }

    private void OnDisable()
    {
        if (observer) observer.OnTargetStatusChanged -= OnTrackingChanged;
        if (enabledSensor && gravitySensor != null && gravitySensor.added)
            InputSystem.DisableDevice(gravitySensor);
        enabledSensor = false;
        gravitySensor = null;
        ResetContent();
    }

    private void OnTrackingChanged(ObserverBehaviour source, TargetStatus status)
    {
        // A moved cube must be visually tracked; an old extended pose is insufficient.
        if (status.Status != Status.TRACKED) ResetContent();
    }

    private void LateUpdate()
    {
        if (!observer || observer.TargetStatus.Status != Status.TRACKED ||
            !TryGetPhysicalUp(out var up))
        {
            ResetContent();
            return;
        }

        int candidate = FindUpperFace(transform.rotation, up, minimumAlignment);
        if (candidate >= 0 && currentFace >= 0 && candidate != currentFace)
        {
            float currentScore = Vector3.Dot(transform.TransformDirection(LocalNormal((Face)currentFace)), up);
            float candidateScore = Vector3.Dot(transform.TransformDirection(LocalNormal((Face)candidate)), up);
            if (currentScore >= minimumAlignment && candidateScore < currentScore + switchMargin)
                candidate = currentFace;
        }

        if (candidate != pendingFace)
        {
            pendingFace = candidate;
            pendingSince = Time.unscaledTime;
        }
        if (candidate != currentFace && Time.unscaledTime - pendingSince >= stableSeconds)
            SetContent(candidate);
    }

    private bool TryGetPhysicalUp(out Vector3 up)
    {
        if (usePhoneGravity && gravitySensor != null && gravitySensor.enabled && arCamera)
        {
            Vector3 gravity = gravitySensor.gravity.ReadValue();
            if (gravity.sqrMagnitude > 0.01f)
            {
                // Input System compensates x/y for screen orientation by default.
                // The sensor z points out of the screen; the rear camera looks into it.
                if (!InputSystem.settings.compensateForScreenOrientation)
                {
                    float angle = Screen.orientation == ScreenOrientation.LandscapeLeft ? 90f :
                        Screen.orientation == ScreenOrientation.LandscapeRight ? -90f :
                        Screen.orientation == ScreenOrientation.PortraitUpsideDown ? 180f : 0f;
                    gravity = Quaternion.Euler(0f, 0f, angle) * gravity;
                }
                up = arCamera.transform.TransformDirection(new Vector3(-gravity.x, -gravity.y, gravity.z)).normalized;
                return true;
            }
        }

        if (horizontalReference &&
            (horizontalReference.TargetStatus.Status == Status.TRACKED ||
             horizontalReference.TargetStatus.Status == Status.EXTENDED_TRACKED))
        {
            up = horizontalReference.transform.up;
            return true;
        }
        if (allowCameraFallback && arCamera)
        {
            // Approximation for webcam testing: camera held level unless tilt is configured.
            Vector3 cameraUp = Quaternion.Euler(-fallbackCameraDownwardTilt, 0f, 0f) * Vector3.up;
            up = arCamera.transform.TransformDirection(cameraUp).normalized;
            return true;
        }
        up = Vector3.zero;
        return false;
    }

    public static Vector3 LocalNormal(Face face)
    {
        switch (face)
        {
            case Face.Back: return Vector3.down;
            case Face.Front: return Vector3.up;
            case Face.Left: return Vector3.left;
            case Face.Right: return Vector3.right;
            case Face.Top: return Vector3.forward;
            case Face.Bottom: return Vector3.back;
            default: throw new ArgumentOutOfRangeException(nameof(face));
        }
    }

    public static int FindUpperFace(Quaternion cubeRotation, Vector3 physicalUp, float threshold)
    {
        if (physicalUp.sqrMagnitude < 0.001f) return -1;
        int best = -1;
        float bestScore = threshold;
        physicalUp.Normalize();
        for (int i = 0; i < 6; i++)
        {
            float score = Vector3.Dot(cubeRotation * LocalNormal((Face)i), physicalUp);
            if (score >= bestScore)
            {
                best = i;
                bestScore = score;
            }
        }
        return best;
    }

    private void ResetContent()
    {
        pendingFace = -2;
        SetContent(-1);
    }

    private void SetContent(int selected)
    {
        currentFace = selected;
        if (faces == null) return;
        foreach (var entry in faces)
        {
            if (entry == null || !entry.content || entry.content == gameObject) continue;
            bool visible = (int)entry.face == selected;
            if (entry.content.activeSelf != visible) entry.content.SetActive(visible);
        }
    }
}
