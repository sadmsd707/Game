using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Interactive draggable steering wheel widget for the mobile & desktop HUD.
    /// Converts horizontal touch/mouse drag across the wheel into smooth [-1, +1] analog steering
    /// and rotates the wheel graphic up to ±maxVisualDegrees around Z.
    /// </summary>
    public class HVW_SteeringWheelControl : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler
    {
        [Tooltip("Local pixel horizontal drag distance corresponding to full lock (+/- 1.0 steer).")]
        public float dragRangePixels = 90f;

        [Tooltip("Maximum visual Z rotation of the steering wheel graphic at full steer lock.")]
        public float maxVisualDegrees = 270f;

        public float SteerOutput { get; private set; }
        public bool  IsHeld      { get; private set; }

        private RectTransform _rect;
        private Image         _wheelImage;
        private Vector2       _pointerDownLocalPos;
        private Color         _idleTint = Color.white;
        private Color         _heldTint = new Color(1.08f, 1.08f, 1.08f, 1f);

        private void Awake()
        {
            _rect       = GetComponent<RectTransform>();
            _wheelImage = GetComponent<Image>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            IsHeld = true;

            // Convert in parent rect coordinates so rotating the wheel itself never shifts local drag X!
            var spaceRect = _rect.parent as RectTransform ?? _rect;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                spaceRect, eventData.position, eventData.pressEventCamera, out _pointerDownLocalPos);

            SteerOutput = 0f;
            if (_wheelImage != null) _wheelImage.color = _heldTint;
            transform.localScale = Vector3.one * 1.04f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsHeld || _rect == null) return;

            var spaceRect = _rect.parent as RectTransform ?? _rect;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                spaceRect, eventData.position, eventData.pressEventCamera, out Vector2 curLocal))
            {
                float dx = curLocal.x - _pointerDownLocalPos.x;
                float range = Mathf.Max(20f, dragRangePixels);
                SteerOutput = Mathf.Clamp(dx / range, -1f, 1f);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            ResetPointerState();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            ResetPointerState();
        }

        public void ForceReset()
        {
            ResetPointerState();
            SetVisualSteer(0f);
        }

        public void SetVisualSteer(float normalizedSteer)
        {
            float clamped = Mathf.Clamp(normalizedSteer, -1f, 1f);
            transform.localRotation = Quaternion.Euler(0f, 0f, -clamped * maxVisualDegrees);
        }

        private void ResetPointerState()
        {
            IsHeld      = false;
            SteerOutput = 0f;
            if (_wheelImage != null) _wheelImage.color = _idleTint;
            transform.localScale = Vector3.one;
        }
    }
}
