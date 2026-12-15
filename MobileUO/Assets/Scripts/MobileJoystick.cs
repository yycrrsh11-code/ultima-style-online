using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class MobileJoystick : MonoBehaviour, IDragHandler, IEndDragHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField]
    private RectTransform background;
    [SerializeField]
    private Image backgroundImage;
    [SerializeField]
    private RectTransform handle;
    [SerializeField]
    private Canvas canvas;
    [SerializeField]
    public float deadZone;
    [SerializeField]
    private float handleRange = 1f;
    [SerializeField]
    private bool blockVerticalInput;
    [SerializeField]
    private bool blockHorizontalInput;
    
    public Vector2 Input { get; private set; }
    
    private int pointerId = -1;
    private CanvasGroup floatingGroup;
    private bool floatingActive;
    public static MobileJoystick FloatingInstance { get; private set; }

    public void BeginFloating(Vector2 screenPosition)
    {
        if (FloatingInstance != this || !isActiveAndEnabled) return;
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(background, screenPosition, camera, out Vector3 position))
            background.position = position;
        ResetPosition();
        floatingActive = true;
        floatingGroup.alpha = 0.40f;
    }

    public void MoveFloating(Vector2 screenPosition)
    {
        if (!floatingActive) return;
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(background, screenPosition, camera, out Vector2 local))
            ApplyDirection(local - background.rect.center);
    }

    public void EndFloating()
    {
        floatingActive = false;
        ResetPosition();
        if (floatingGroup != null) floatingGroup.alpha = 0f;
    }
    
    public void SetSize(float size)
    {
        background.sizeDelta = Vector2.one * size;
        handle.sizeDelta = Vector2.one * size * 0.5f;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != pointerId)
        {
            return;
        }

        Vector2 pointerPosition;
        if (UserPreferences.UseLegacyJoystick.CurrentValue == (int) PreferenceEnums.UseLegacyJoystick.On)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(background, eventData.position, null, out pointerPosition);
        }
        else
        {
            var backgroundPosition = background.position;
            var eventDataPosition = eventData.position;
            pointerPosition = new Vector2(eventDataPosition.x - backgroundPosition.x, eventDataPosition.y - backgroundPosition.y);
            pointerPosition /= canvas.scaleFactor;
        }

        ApplyDirection(pointerPosition);
    }

    private void ApplyDirection(Vector2 pointerPosition)
    {
        var extent = background.rect.size * 0.5f * handleRange;
        if (extent.x <= 0f || extent.y <= 0f) { ResetPosition(); return; }
        
        var horizontalInput = pointerPosition.x / extent.x;
        var verticalInput = pointerPosition.y / extent.y;
        Input = new Vector2(blockHorizontalInput ? 0f : horizontalInput, blockVerticalInput ? 0f : verticalInput);

        var magnitude = Input.magnitude;
        Input = magnitude > 1.0f ? Input.normalized : Input;
        handle.localPosition = new Vector2(Input.x * extent.x, Input.y * extent.y);
        if (magnitude < deadZone)
        {
            Input = Vector2.zero;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != pointerId)
        {
            return;
        }
        
        ResetPosition();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (FloatingInstance == this || eventData.pointerEnter != gameObject)
        {
            return;
        }

        pointerId = eventData.pointerId;
        
        OnDrag(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != pointerId)
        {
            return;
        }
        
        OnEndDrag(eventData);
    }

    private void ResetPosition()
    {
        Input = Vector2.zero;
        handle.position = background.position;
    }
    
    private void OnEnable()
    {
        if (Application.isMobilePlatform)
        {
            FloatingInstance = this;
            floatingGroup = background.GetComponent<CanvasGroup>();
            if (floatingGroup == null) floatingGroup = background.gameObject.AddComponent<CanvasGroup>();
            floatingGroup.blocksRaycasts = false;
            floatingGroup.interactable = false;
            backgroundImage.raycastTarget = false;
            EndFloating();
        }
        else backgroundImage.raycastTarget = true;
    }

    private void OnDisable()
    {
        backgroundImage.raycastTarget = false;
        if (FloatingInstance == this)
        {
            EndFloating();
            FloatingInstance = null;
        }
        else ResetPosition();
        pointerId = -1;
    }
}