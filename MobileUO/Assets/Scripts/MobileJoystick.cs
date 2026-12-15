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
    
    private const int NoPointer = int.MinValue;
    private int pointerId = NoPointer;
    private CanvasGroup joystickGroup;
    private const float IdleOpacity = 0.18f;
    private const float ActiveOpacity = 0.35f;

    private void SetOpacity(float alpha)
    {
        if (joystickGroup != null) joystickGroup.alpha = alpha;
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
        
        ReleasePointer();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (pointerId != NoPointer || eventData.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.RectangleContainsScreenPoint(background, eventData.position, eventData.pressEventCamera))
        {
            return;
        }

        pointerId = eventData.pointerId;
        SetOpacity(Application.isMobilePlatform ? ActiveOpacity : 1f);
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
        if (handle != null && background != null) handle.position = background.position;
    }
    
    private void ReleasePointer()
    {
        pointerId = NoPointer;
        ResetPosition();
        SetOpacity(Application.isMobilePlatform ? IdleOpacity : 1f);
    }

    private void OnEnable()
    {
        if (background == null || backgroundImage == null || handle == null || canvas == null)
        {
            if (backgroundImage != null) backgroundImage.raycastTarget = false;
            ReleasePointer();
            enabled = false;
            return;
        }
        joystickGroup = background.GetComponent<CanvasGroup>();
        if (joystickGroup == null) joystickGroup = background.gameObject.AddComponent<CanvasGroup>();
        joystickGroup.blocksRaycasts = true;
        joystickGroup.interactable = true;
        backgroundImage.raycastTarget = true;
        ReleasePointer();
    }

    private void OnDisable()
    {
        if (backgroundImage != null) backgroundImage.raycastTarget = false;
        ReleasePointer();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) ReleasePointer();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) ReleasePointer();
    }
}
