using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The menu's Online button, the host/join screen and the lobby
public class OnlineMenu : MonoBehaviour
{
    private const int CodeLength = 6;

    private static readonly Color Ink = new Color32(0xB5, 0x62, 0x22, 0xFF);
    private static readonly Color Cream = new Color32(0xFF, 0xF1, 0xD0, 0xFF);
    private static readonly Dictionary<int, CharacterData> Characters = new Dictionary<int, CharacterData>();

    private MainMenuManager menu;
    private OnlineGame online;

    private GameObject mainPanel;
    private GameObject connectScreen;
    private GameObject lobbyScreen;

    private Button hostButton;
    private Button joinButton;
    private Button startButton;
    private PixelText codeEntry;
    private PixelText status;
    private PixelText lobbyCode;
    private PixelText playerCount;
    private readonly Dictionary<int, MaskSelection> cards = new Dictionary<int, MaskSelection>();

    private InputSystemUIInputModule uiInput;
    private InputActionAsset sharedActions;
    private InputActionAsset menuActions;

    private string typed = "";
    private float copiedUntil;
    private bool isOpen;
    private bool dirty;
    private int submitHeldFrame;

    public static CharacterData GetCharacter(int mask) => Characters.TryGetValue(mask, out CharacterData data) ? data : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        MainMenuManager menu = FindFirstObjectByType<MainMenuManager>();
        if (menu != null)
        {
            menu.gameObject.AddComponent<OnlineMenu>();
        }
        else if (OnlineGame.IsOnline && scene.name == "EndScene")
        {
            // Lets a gamepad press the only button
            Button back = FindFirstObjectByType<Button>();
            if (back != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(back.gameObject);
        }
    }

    private void Start()
    {
        menu = GetComponent<MainMenuManager>();
        online = OnlineGame.GetOrCreate();
        online.Changed += MarkDirty;
        mainPanel = menu.panelList[(int)MenuState.Main];

        foreach (MaskSelection card in menu.panelList[(int)MenuState.Character].GetComponentsInChildren<MaskSelection>(true))
        {
            Characters[card.GetCharacterData().characterID] = card.GetCharacterData();
        }

        AddMenuButton();
        BuildConnectScreen();
        BuildLobby();

        if (Keyboard.current != null) Keyboard.current.onTextInput += Type;

        // Back from an online match, or dropped out of one
        if (online.Connected || online.Error != "") Open();
    }

    private void OnDestroy()
    {
        if (online != null) online.Changed -= MarkDirty;
        if (Keyboard.current != null) Keyboard.current.onTextInput -= Type;
        if (menuActions != null) Destroy(menuActions);
    }

    // The cursors share the menu's controls and switch them off when they go, so the
    // online screens get their own copy. In it, moving the mouse doesn't move the selection.
    private void UseOwnControls()
    {
        uiInput = FindFirstObjectByType<InputSystemUIInputModule>();
        if (uiInput == null || uiInput.actionsAsset == null) return;

        sharedActions = uiInput.actionsAsset;
        menuActions = Instantiate(sharedActions);
        InputActionMap map = menuActions.FindActionMap("UI", true);
        InputAction navigate = map.FindAction("Navigate", true);
        for (int i = 0; i < navigate.bindings.Count; i++)
        {
            if (navigate.bindings[i].path == "<Pointer>/position")
            {
                navigate.ApplyBindingOverride(i, new InputBinding { overrideProcessors = "scaleVector2(x=0,y=0)" });
            }
        }

        uiInput.actionsAsset = menuActions;
        map.Enable();
    }

    private void UseSharedControls()
    {
        if (menuActions == null) return;

        uiInput.actionsAsset = sharedActions;
        sharedActions.FindActionMap("UI", true).Enable();
        Destroy(menuActions);
        menuActions = null;
    }

    private void MarkDirty() => dirty = true;

    // --- Building ---

    private void AddMenuButton()
    {
        // Makes room between Start and Settings
        string[] order = { "Play", "Online", "Settings", "Quit" };
        Button button = MakeButton(mainPanel.transform, "Online", Vector2.zero, new Vector2(400f, 76f), Open);

        for (int i = 0; i < order.Length; i++)
        {
            RectTransform rect = mainPanel.transform.Find(order[i]) as RectTransform;
            if (rect != null) rect.anchoredPosition = new Vector2(137f, -185f - i * 95f);
        }

        button.transform.SetSiblingIndex(mainPanel.transform.Find("Play").GetSiblingIndex() + 1);
    }

    private void BuildConnectScreen()
    {
        connectScreen = MakeScreen("Online Connect");
        Transform root = connectScreen.transform;

        hostButton = MakeButton(root, "Host", new Vector2(-330f, 60f), new Vector2(460f, 130f), () => _ = online.HostGame());
        MakeButton(root, "", new Vector2(330f, 60f), new Vector2(460f, 130f), null);
        codeEntry = MakeText(root, new Vector2(330f, 63f), 9f, Ink);
        joinButton = MakeButton(root, "Join", new Vector2(330f, -90f), new Vector2(460f, 110f), Join);
        status = MakeText(root, new Vector2(0f, 230f), 7f, Cream);
        MakeButton(root, "Back", new Vector2(-742f, -434f), new Vector2(262f, 104f), Close);
    }

    private void BuildLobby()
    {
        // The same cards as the normal mask screen
        lobbyScreen = Instantiate(menu.panelList[(int)MenuState.Character], transform);
        lobbyScreen.name = "Online Lobby";
        lobbyScreen.SetActive(false);

        foreach (MaskSelection card in lobbyScreen.GetComponentsInChildren<MaskSelection>(true))
        {
            int mask = card.GetCharacterData().characterID;
            cards[mask] = card;

            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = card.GetComponentInChildren<Image>(true);
            ColorBlock colors = button.colors;
            colors.selectedColor = colors.highlightedColor = new Color(1f, 0.85f, 0.5f);
            button.colors = colors;
            button.onClick.AddListener(() => online.PickMask(mask));
        }

        Button back = lobbyScreen.transform.Find("Back").GetComponent<Button>();
        back.onClick = new Button.ButtonClickedEvent();
        back.onClick.AddListener(online.Leave);

        Button copy = MakeButton(lobbyScreen.transform, "", new Vector2(0f, 480f), new Vector2(460f, 100f), CopyCode);
        lobbyCode = MakeText(copy.transform, new Vector2(0f, 3f), 9f, Ink);
        playerCount = MakeText(lobbyScreen.transform, new Vector2(742f, -434f), 8f, Cream);

        startButton = Instantiate(menu.allSelectedPanel.GetComponentInChildren<Button>(true), lobbyScreen.transform);
        RectTransform rect = startButton.transform as RectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, -390f);
        startButton.onClick = new Button.ButtonClickedEvent();
        startButton.onClick.AddListener(online.StartMatch);
    }

    private GameObject MakeScreen(string name)
    {
        GameObject screen = new GameObject(name, typeof(RectTransform));
        screen.transform.SetParent(transform, false);
        RectTransform rect = screen.transform as RectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        screen.SetActive(false);
        return screen;
    }

    private static Button MakeButton(Transform parent, string label, Vector2 position, Vector2 size, Action onClick)
    {
        GameObject holder = new GameObject(label == "" ? "Code" : label, typeof(RectTransform), typeof(CanvasRenderer));
        holder.transform.SetParent(parent, false);
        RectTransform rect = holder.transform as RectTransform;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        PixelPanel panel = holder.AddComponent<PixelPanel>();
        if (label != "") MakeText(holder.transform, new Vector2(0f, 3f), size.y / 13f, Ink).Text = label;
        if (onClick == null) return null;

        Button button = holder.AddComponent<Button>();
        button.targetGraphic = panel;
        button.onClick.AddListener(() => onClick());
        return button;
    }

    private static PixelText MakeText(Transform parent, Vector2 position, float pixel, Color color)
    {
        GameObject holder = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer));
        holder.transform.SetParent(parent, false);
        (holder.transform as RectTransform).anchoredPosition = position;

        PixelText text = holder.AddComponent<PixelText>();
        text.raycastTarget = false;
        text.color = color;
        text.Pixel = pixel;
        return text;
    }

    // --- Using it ---

    private void Open()
    {
        if (isOpen) return;

        isOpen = true;
        typed = "";
        GameManager.Instance.SetLocalJoining(false);
        UseOwnControls();
        submitHeldFrame = Time.frameCount;
        mainPanel.SetActive(false);
        PlayMusic(true);
        Refresh();
    }

    private void Close()
    {
        if (!isOpen || online.Busy) return;

        isOpen = false;
        online.ClearError();
        connectScreen.SetActive(false);
        lobbyScreen.SetActive(false);
        mainPanel.SetActive(true);
        UseSharedControls();
        GameManager.Instance.SetLocalJoining(true);
        PlayMusic(false);
    }

    private static void PlayMusic(bool select)
    {
        if (MusicManager.Instance == null) return;
        MusicManager.Instance.isSelect = select;
        MusicManager.Instance.PlaySelectMusic();
    }

    private void Join()
    {
        if (typed.Length == CodeLength) _ = online.JoinGame(typed);
    }

    private void CopyCode()
    {
        if (online.Code == "") return;
        GUIUtility.systemCopyBuffer = online.Code;
        copiedUntil = Time.unscaledTime + 1f;
    }

    private void Type(char letter)
    {
        if (!connectScreen.activeSelf || online.Busy) return;

        if (letter == '\b')
        {
            if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1);
        }
        else if (typed.Length < CodeLength && letter < 128 && char.IsLetterOrDigit(letter))
        {
            typed += char.ToUpperInvariant(letter);
        }
    }

    private void Paste()
    {
        typed = "";
        foreach (char letter in GUIUtility.systemCopyBuffer ?? "") Type(letter);
    }

    private void Update()
    {
        if (!isOpen || !connectScreen.activeSelf) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.ctrlKey.isPressed && keyboard.vKey.wasPressedThisFrame) Paste();

        codeEntry.Text = typed.PadRight(CodeLength, '_');

        // Keys used for typing also move the selection, so hold it on Join
        if (typed.Length > 0) Select(joinButton);
    }

    private void LateUpdate()
    {
        if (!isOpen) return;

        if (dirty) Refresh();
        if (lobbyScreen.activeSelf) lobbyCode.Text = Time.unscaledTime < copiedUntil ? "Copied" : online.Code;

        // Always leave something selected for gamepads. Waiting for the button to come back up
        // stops the press that opened a screen from also pressing a button on it.
        EventSystem events = EventSystem.current;
        if (SubmitIsHeld()) submitHeldFrame = Time.frameCount;
        if (online.Busy || events == null || Time.frameCount - submitHeldFrame < 3) return;

        GameObject current = events.currentSelectedGameObject;
        if (current == null || !current.activeInHierarchy)
        {
            Select(lobbyScreen.activeSelf ? cards[0].GetComponent<Button>() : hostButton);
        }
    }

    private bool SubmitIsHeld()
    {
        if (menuActions == null) return false;

        foreach (InputControl control in menuActions.FindActionMap("UI", true).FindAction("Submit", true).controls)
        {
            if (control.IsPressed()) return true;
        }

        return false;
    }

    private void Refresh()
    {
        dirty = false;
        bool connected = online.Connected && !online.Busy;

        if (connectScreen.activeSelf == connected || lobbyScreen.activeSelf != connected)
        {
            connectScreen.SetActive(!connected);
            lobbyScreen.SetActive(connected);
            dirty = connected; // The cards set themselves up on their first frame
        }

        status.Text = online.Busy ? "Connecting" : online.Error;
        hostButton.interactable = joinButton.interactable = !online.Busy;
        if (!connected) return;

        int count = 0;
        foreach (OnlineGame.Slot slot in online.Slots)
        {
            if (slot.used) count++;
        }
        playerCount.Text = count + "/" + OnlineGame.MaxPlayers;

        foreach (KeyValuePair<int, MaskSelection> card in cards)
        {
            int owner = Array.FindIndex(online.Slots, slot => slot.used && slot.mask == card.Key);
            if (owner >= 0) card.Value.MaskSelected(owner);
            else card.Value.MaskUnselected();
        }

        startButton.gameObject.SetActive(online.CanStart);
    }

    private static void Select(Button button)
    {
        EventSystem events = EventSystem.current;
        if (events != null && events.currentSelectedGameObject != button.gameObject) events.SetSelectedGameObject(button.gameObject);
    }
}
