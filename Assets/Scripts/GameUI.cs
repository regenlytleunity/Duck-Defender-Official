using UnityEngine;
using UnityEngine.UI; 
using TMPro;
using System.Collections;

public class GameUI : MonoBehaviour
{
    public static GameUI Instance; 
    public TMP_FontAsset UIFont;
    [Tooltip("Optional artwork for dropped keys and the HUD. Uses the CombatIcons key when unassigned.")]
    public Sprite KeyIcon;

    [Header("HUD")]
    public TextMeshProUGUI WaveText;
    public TextMeshProUGUI EnemiesLeftText;
    
    [Header("Player Health Bar")]
    [Tooltip("Sprite-based health bar (green overlay on red background). Use this instead of the old Slider.")]
    public SpriteHealthBar PlayerHealthBar;
    
    [Header("XP HUD")]
    [Tooltip("Sprite-based XP bar (fill overlay on background). Use this instead of the old Slider.")]
    public SpriteXPBar XPBar;
    public TextMeshProUGUI LevelText;

    [Header("Economy HUD")]
    public TextMeshProUGUI CoinText; 

    [Header("Banners")]
    public GameObject WaveBannerObject;
    public TextMeshProUGUI WaveBannerText;

    [Header("Game Over")]
    public GameObject GameOverScreen; 

    [Header("Visual FX")]
    public GameObject DamagePopupPrefab; 
    public Transform PopupCanvas;
    TMP_Text _soloHealthText;
    TMP_Text _keyText;
    RectTransform _keyDecor;
    int _healthCurrent, _healthMax;
    Transform _heartDecor, _xpDecor, _coinDecor;
    Material _xpMaterial;

    void Awake()
    {
        Instance = this;
        CoopUIElements.SetFont(UIFont);
        _heartDecor = PlayerHealthBar != null ? PlayerHealthBar.transform.parent.Find("HeartDecor") : null;
        _xpDecor = XPBar != null ? XPBar.transform.parent.Find("ExpDecor") : null;
        _coinDecor = CoinText != null ? CoinText.transform.parent.Find("CoinDecor") : null;
        // Hide the authored HUD before the first rendered practice frame, including
        // its sibling decorations rather than only the bar/text GameObjects.
        if (TutorialDirector.CoreActive && TutorialDirector.Progress.Stage == TutorialStage.Basics)
        {
            ShowTutorialDecor(false, false);
            if (PlayerHealthBar != null) PlayerHealthBar.gameObject.SetActive(false);
            if (XPBar != null) XPBar.gameObject.SetActive(false);
            if (LevelText != null) LevelText.gameObject.SetActive(false);
            if (CoinText != null) CoinText.gameObject.SetActive(false);
            if (WaveText != null) WaveText.gameObject.SetActive(false);
            if (EnemiesLeftText != null) EnemiesLeftText.gameObject.SetActive(false);
        }
    }

    void Start()
    {
        StyleExperienceBar();
        LayoutEconomyHUD();
        if (LocalCoopSession.Multiplayer || PlayerHealthBar == null) return;
        var bar = (RectTransform)PlayerHealthBar.transform;
        if (_heartDecor != null) _heartDecor.gameObject.SetActive(false);
        CoopUIElements.Stretch(bar, new Vector2(.02f, .875f), new Vector2(.23f, .915f));
        if (PlayerHealthBar.Background != null) { CoopUIElements.Stretch(PlayerHealthBar.Background.rectTransform, Vector2.zero, Vector2.one); PlayerHealthBar.Background.preserveAspect = false; }
        if (PlayerHealthBar.Overlay != null)
        {
            CoopUIElements.Stretch(PlayerHealthBar.Overlay.rectTransform, Vector2.zero, Vector2.one);
            PlayerHealthBar.Overlay.preserveAspect = false;
            PlayerHealthBar.Overlay.rectTransform.offsetMin = new Vector2(5, 5);
            PlayerHealthBar.Overlay.rectTransform.offsetMax = new Vector2(-5, -5);
        }
        var label = CoopUIElements.Panel(bar, "Health label", new Vector2(0, 1.05f), new Vector2(1, 1.85f), new Color(.04f, .06f, .09f, .88f));
        label.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
        _soloHealthText = CoopUIElements.Text(label, _healthCurrent + " / " + _healthMax, Vector2.zero, Vector2.one, 22);
        if (XPBar != null) CoopUIElements.Stretch((RectTransform)XPBar.transform, new Vector2(.02f, .795f), new Vector2(.23f, .835f));
        if (LevelText != null)
        {
            CoopUIElements.Stretch(LevelText.rectTransform, new Vector2(.02f, .837f), new Vector2(.23f, .869f));
            LevelText.margin = Vector4.zero; LevelText.alignment = TextAlignmentOptions.Center;
            LevelText.enableAutoSizing = true; LevelText.fontSize = LevelText.fontSizeMax = 22; LevelText.fontSizeMin = 18;
            CoopUIElements.WhiteInfill(LevelText);
        }
    }

    void LayoutEconomyHUD()
    {
        if (CoinText == null) return;
        bool coop = LocalCoopSession.Multiplayer;
        // Solo row centers: health .895, XP .815, coins .735, keys .655.
        // Co-op currencies occupy the top-left space above the classic health rows.
        float center = coop ? .955f : .735f;
        float spacing = coop ? .06f : .08f;
        float left = coop ? .012f : .02f, right = coop ? .03f : .048f;
        var iconMin = new Vector2(left, center - .02f);
        var iconMax = new Vector2(right, center + .02f);
        if (_coinDecor is RectTransform coin)
        {
            coin.pivot = new Vector2(.5f, .5f);
            CoopUIElements.Stretch(coin, iconMin, iconMax);
            var image = coin.GetComponent<Image>();
            if (image != null) { image.preserveAspect = true; image.raycastTarget = false; }
        }
        var textMin = new Vector2(coop ? .035f : .053f, center - .0255f);
        var textMax = new Vector2(coop ? .18f : .23f, center + .0255f);
        CoopUIElements.Stretch(CoinText.rectTransform, textMin, textMax);
        CoinText.margin = Vector4.zero;
        CoinText.alignment = TextAlignmentOptions.MidlineLeft;
        CoinText.enableAutoSizing = true;
        CoinText.fontSizeMax = coop ? 32 : 42;
        CoopUIElements.WhiteInfill(CoinText);

        Vector2 offset = Vector2.down * spacing;
        _keyDecor = CoopUIElements.Panel(CoinText.transform.parent, "KeyDecor", iconMin + offset, iconMax + offset, Color.white);
        var keyImage = _keyDecor.GetComponent<Image>();
        keyImage.sprite = KeyIcon != null ? KeyIcon : CombatStatus.Icon(11);
        keyImage.preserveAspect = true; keyImage.raycastTarget = false;
        // The shared sheet's key has padding; match its visible width to the coin.
        if (KeyIcon == null) _keyDecor.localScale = Vector3.one * 1.25f;
        _keyText = CoopUIElements.Text(CoinText.transform.parent, "", textMin + offset, textMax + offset, CoinText.fontSizeMax);
        _keyText.name = "KeyText";
        _keyText.alignment = TextAlignmentOptions.MidlineLeft;
        UpdateKeyText(SaveSystem.LoadData().Keys);
        bool visible = CoinText.gameObject.activeSelf && !TutorialDirector.CoreActive;
        _keyDecor.gameObject.SetActive(visible); _keyText.gameObject.SetActive(visible);
    }

    void StyleExperienceBar()
    {
        if (_xpDecor != null) _xpDecor.gameObject.SetActive(false);
        if (XPBar == null || PlayerHealthBar == null) return;
        if (XPBar.Background != null && PlayerHealthBar.Background != null)
        {
            XPBar.Background.sprite = PlayerHealthBar.Background.sprite;
            XPBar.Background.color = new Color(.28f, .3f, .38f);
            XPBar.Background.preserveAspect = false;
            CoopUIElements.Stretch(XPBar.Background.rectTransform, Vector2.zero, Vector2.one);
        }
        if (XPBar.Overlay != null && PlayerHealthBar.Overlay != null)
        {
            XPBar.Overlay.sprite = PlayerHealthBar.Overlay.sprite;
            XPBar.Overlay.color = Color.white; XPBar.Overlay.preserveAspect = false;
            XPBar.Overlay.type = Image.Type.Filled; XPBar.Overlay.fillMethod = Image.FillMethod.Horizontal; XPBar.Overlay.fillOrigin = 0;
            CoopUIElements.Stretch(XPBar.Overlay.rectTransform, Vector2.zero, Vector2.one);
            XPBar.Overlay.rectTransform.offsetMin = new Vector2(5, 5); XPBar.Overlay.rectTransform.offsetMax = new Vector2(-5, -5);
            var shader = Resources.Load<Shader>("HealthPalette");
            if (shader != null)
            {
                _xpMaterial = new Material(shader); _xpMaterial.SetColor("_PlayerColor", new Color(.2f, .65f, 1));
                XPBar.Overlay.material = _xpMaterial;
            }
        }
    }

    public void ShowTutorialDecor(bool xp, bool coins)
    {
        // The classic numeric health bar replaces the standalone heart decoration.
        if (_heartDecor != null) _heartDecor.gameObject.SetActive(false);
        if (_xpDecor != null) _xpDecor.gameObject.SetActive(false);
        if (_coinDecor != null) _coinDecor.gameObject.SetActive(coins);
        bool keys = coins && !TutorialDirector.CoreActive;
        if (_keyDecor != null) _keyDecor.gameObject.SetActive(keys);
        if (_keyText != null) _keyText.gameObject.SetActive(keys);
    }

    public void ShowDamagePopup(Vector3 worldPos, int amount, bool isCrit)
    {
        if (DamagePopupPrefab != null && PopupCanvas != null)
        {
            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
            GameObject popup = Instantiate(DamagePopupPrefab, PopupCanvas);
            popup.transform.position = screenPos;

            DamagePopup dp = popup.GetComponent<DamagePopup>();
            if (dp != null) dp.Setup(amount, isCrit);
        }
    }

    // --- HUD Updates ---
    public void UpdateCoinText(int coins)
    {
        if (CoinText != null) CoinText.text = coins.ToString("N0");
    }

    public void UpdateKeyText(int keys)
    {
        if (_keyText != null) _keyText.text = keys.ToString("N0");
    }

    public void UpdatePlayerHealth(int current, int max)
    {
        _healthCurrent = current; _healthMax = max;
        if (_soloHealthText != null) _soloHealthText.text = current + " / " + max;
        if (PlayerHealthBar != null)
        {
            PlayerHealthBar.UpdateHealth(current, max);
        }
    }

    public void UpdateXPBar(int current, int max, int level)
    {
        if (XPBar != null)
        {
            XPBar.UpdateXP(current, max);
        }
        if (LevelText != null) LevelText.text = "LVL " + level;
    }

    public void ShowGameOver()
    {
        if (GameOverScreen != null) GameOverScreen.SetActive(true);
    }

    public void UpdateWaveText(int wave) => WaveText.text = "WAVE: " + wave;
    public void UpdateEnemiesLeft(int count) => EnemiesLeftText.text = "ENEMIES: " + count;
    public void ShowWaveBanner(int wave) => StartCoroutine(BannerRoutine(wave));

    void OnDestroy() { if (_xpMaterial != null) Destroy(_xpMaterial); }

    private IEnumerator BannerRoutine(int wave)
    {
        WaveBannerObject.SetActive(true);
        WaveBannerText.text = "WAVE " + wave;
        yield return new WaitForSeconds(3.0f);
        WaveBannerObject.SetActive(false);
    }
}
