using System.Collections.Generic;
using DG.Tweening;
using PreferenceEnums;
using UnityEngine;
using UnityEngine.UI;

public class MenuPresenter : MonoBehaviour
{
    [SerializeField] private Button menuButton;
    [SerializeField] private RectTransform listTransform;
    [SerializeField] private Vector3 listOpenPosition;
    [SerializeField] private Vector3 listClosedPosition;
    [SerializeField] private float listTweenDuration;
    [SerializeField] private OptionEnumView optionEnumViewInstance;
    [SerializeField] private Text headerTemplate;
    [SerializeField] private GameObject customizeJoystickButtonGameObject;
    [SerializeField] private GameObject loginButtonGameObject;
    [SerializeField] private GameObject quitButtonGameObject;
    [SerializeField] private GameObject showConsoleButtonGameObject;
    [SerializeField] private ClientRunner clientRunner;

    private readonly List<OptionEnumView> optionEnumViews = new List<OptionEnumView>();
    private Text travelMenuEntry;
    private Text autoHuntMenuEntry;
    
    private bool menuOpened;

    void Awake()
    {
        KoreanUiFont.ApplyToHierarchy(gameObject);
        menuButton.onClick.AddListener(OnMenuButtonClicked);
        
        //Only show login/quit buttons when UO client is running and we're in the login scene
        quitButtonGameObject.transform.SetAsFirstSibling();
        quitButtonGameObject.SetActive(false);
        loginButtonGameObject.transform.SetAsFirstSibling();
        loginButtonGameObject.SetActive(false);

        AddHeader("모바일 메뉴");
        GetOptionEnumViewInstance().Initialize(typeof(ShowCloseButtons), UserPreferences.ShowCloseButtons, "창 닫기 버튼", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(ShowModifierKeyButtons), UserPreferences.ShowModifierKeyButtons, "보조 키 버튼 표시", false, false);
//#if ENABLE_INTERNAL_ASSISTANT
        GetOptionEnumViewInstance().Initialize(typeof(EnableAssistant), UserPreferences.EnableAssistant, "보조 기능 사용", false, false);
//#endif

        AddHeader("화면");
        GetOptionEnumViewInstance().Initialize(typeof(ScaleSizes), UserPreferences.ScaleSize, "화면 배율", true, true);
        GetOptionEnumViewInstance().Initialize(typeof(EnlargeSmallButtons), UserPreferences.EnlargeSmallButtons, "작은 버튼 확대", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(TargetFrameRates), UserPreferences.TargetFrameRate, "목표 프레임", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(ForceUseXbr), UserPreferences.ForceUseXbr, "XBR 사용", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(TextureFilterMode), UserPreferences.TextureFiltering, "텍스처 필터", false, false);

        AddHeader("조작");
        GetOptionEnumViewInstance().Initialize(typeof(ContainerItemSelection), UserPreferences.ContainerItemSelection, "가방 아이템 선택", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(VisualizeFingerInput), UserPreferences.VisualizeFingerInput, "터치 위치 표시", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(UseMouseOnMobile), UserPreferences.UseMouseOnMobile, "마우스 조작", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(DisableTouchscreenKeyboardOnMobile), UserPreferences.DisableTouchscreenKeyboardOnMobile, "터치 키보드 비활성화", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(JoystickSizes), UserPreferences.JoystickSize, "조이스틱 크기", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(JoystickOpacity), UserPreferences.JoystickOpacity, "조이스틱 투명도", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(JoystickDeadZone), UserPreferences.JoystickDeadZone, "조이스틱 반응 영역", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(JoystickRunThreshold), UserPreferences.JoystickRunThreshold, "달리기 감도", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(UseLegacyJoystick), UserPreferences.UseLegacyJoystick, "기존 조이스틱 사용", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(JoystickCancelsFollow), UserPreferences.JoystickCancelsFollow, "조이스틱으로 따라가기 취소", false, false);

        AddTravelMenuEntry();
        AddAutoHuntMenuEntry();
        
        //Only show customize joystick button when UO client is running and we're in the game scene
        customizeJoystickButtonGameObject.transform.SetAsLastSibling();
        customizeJoystickButtonGameObject.SetActive(false);

        AddHeader("개발자 설정");
        GetOptionEnumViewInstance().Initialize(typeof(ShowErrorDetails), UserPreferences.ShowErrorDetails, "오류 상세 정보", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(UseDrawTexture), UserPreferences.UseDrawTexture, "DrawTexture 사용", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(UseSpriteSheet), UserPreferences.UseSpriteSheet, "스프라이트 시트 사용", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(SpriteSheetSize), UserPreferences.SpriteSheetSize, "스프라이트 시트 크기", false, false);
        GetOptionEnumViewInstance().Initialize(typeof(UseProfiler), UserPreferences.UseProfiler, "프로파일러 사용", false, false);

        showConsoleButtonGameObject.transform.SetAsLastSibling();

        clientRunner.SceneChanged += OnUoSceneChanged;

        //Options that are hidden by default
        optionEnumViewInstance.gameObject.SetActive(false);
        headerTemplate.gameObject.SetActive(false);
    }   

    private void OnUoSceneChanged(bool isGameScene)
    {
        customizeJoystickButtonGameObject.SetActive(isGameScene);
        loginButtonGameObject.SetActive(isGameScene == false);
        quitButtonGameObject.SetActive(isGameScene == false);
        travelMenuEntry.gameObject.SetActive(isGameScene);
        autoHuntMenuEntry.gameObject.SetActive(isGameScene);
    }

    private void AddTravelMenuEntry()
    {
        travelMenuEntry = Instantiate(headerTemplate, headerTemplate.transform.parent);
        travelMenuEntry.text = "순간이동";
        travelMenuEntry.color = new Color(0.82f, 0.67f, 0.32f, 1f);
        travelMenuEntry.gameObject.name = "DungeonTravelMenuEntry";
        KoreanUiFont.ApplyToHierarchy(travelMenuEntry.gameObject);

        var travelButton = travelMenuEntry.GetComponent<Button>();
        if (travelButton == null)
        {
            travelButton = travelMenuEntry.gameObject.AddComponent<Button>();
        }

        travelButton.targetGraphic = travelMenuEntry;
        travelButton.onClick.AddListener(clientRunner.OpenDungeonTravel);
        travelMenuEntry.gameObject.SetActive(false);
    }

    private void AddAutoHuntMenuEntry()
    {
        autoHuntMenuEntry = Instantiate(headerTemplate, headerTemplate.transform.parent);
        autoHuntMenuEntry.text = "자동사냥";
        autoHuntMenuEntry.color = new Color(0.82f, 0.67f, 0.32f, 1f);
        autoHuntMenuEntry.gameObject.name = "AutoHuntMenuEntry";
        KoreanUiFont.ApplyToHierarchy(autoHuntMenuEntry.gameObject);

        var button = autoHuntMenuEntry.GetComponent<Button>();
        if (button == null)
        {
            button = autoHuntMenuEntry.gameObject.AddComponent<Button>();
        }

        button.targetGraphic = autoHuntMenuEntry;
        button.onClick.AddListener(clientRunner.OpenAutoHunt);
        autoHuntMenuEntry.gameObject.SetActive(false);
    }

    private OptionEnumView GetOptionEnumViewInstance()
    {
        var instance = Instantiate(optionEnumViewInstance.gameObject, optionEnumViewInstance.transform.parent).GetComponent<OptionEnumView>();
        KoreanUiFont.ApplyToHierarchy(instance.gameObject);
        optionEnumViews.Add(instance);
        return instance;
    }

    private void AddHeader(string title)
    {
        var header = Instantiate(headerTemplate, optionEnumViewInstance.transform.parent);
        KoreanUiFont.ApplyToHierarchy(header.gameObject);
        header.text = title;
        header.gameObject.SetActive(true);
        header.transform.SetAsLastSibling();
    }

    private void OnMenuButtonClicked()
    {
        menuOpened = !menuOpened;

        DOTween.Kill(listTransform);

        if (menuOpened)
        {
            listTransform.DOLocalMove(listOpenPosition, listTweenDuration);
        }
        else
        {
            listTransform.DOLocalMove(listClosedPosition, listTweenDuration);
        }
    }
}
