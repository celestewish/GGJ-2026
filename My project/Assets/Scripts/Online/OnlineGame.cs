using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Online play: the host's computer runs the real match. Everyone else sends their
// controls and draws what the host says is happening.
public class OnlineGame : MonoBehaviour
{
    public const int MaxPlayers = 4;

    private const float SendInterval = 0.04f;
    private const float ViewDelay = 0.1f;
    private const float LoadTimeout = 15f;

    public struct Slot
    {
        public bool used;
        public ulong client;
        public int mask; // -1 until picked
    }

    private class Snapshot
    {
        public float time;
        public List<CharacterState> states = new List<CharacterState>();
    }

    public static OnlineGame Instance { get; private set; }
    public static bool IsOnline => Instance != null && Instance.Connected;

    public event Action Changed;

    public bool Connected { get; private set; }
    public bool Busy { get; private set; }
    public bool IsHost => network != null && network.IsServer;
    public string Code => session != null ? session.Code : "";
    public string Error { get; private set; } = "";
    public int LocalSlot { get; private set; } = -1;
    public Slot[] Slots { get; } = new Slot[MaxPlayers];

    // Replaceable so the game can be driven without a keyboard or gamepad
    public Func<PlayerCommand> CommandSource;

    private NetworkManager network;
    private ISession session;

    private bool playing;
    private bool leaving;
    private bool cancelled;
    private Task leaveTask = Task.CompletedTask;
    private ISession unleft; // A session we couldn't tell the service we left, because we were offline
    private int matchId;
    private OnlineInput input;
    private PlayerCommand command;
    private float nextSend;

    private readonly CharacterParentClass[] players = new CharacterParentClass[MaxPlayers];
    private readonly Dictionary<byte, CharacterParentClass> decoys = new Dictionary<byte, CharacterParentClass>();
    private readonly Dictionary<byte, byte> decoyMasks = new Dictionary<byte, byte>();
    private readonly List<byte> expired = new List<byte>();
    private byte nextDecoy = MaxPlayers;

    // Host only
    private readonly PlayerCommand[] commands = new PlayerCommand[MaxPlayers];
    private readonly PlayerCommand[] lastCommands = new PlayerCommand[MaxPlayers];
    private readonly bool[] loaded = new bool[MaxPlayers];
    private bool spawned;

    // Joining players only
    private readonly List<Snapshot> snapshots = new List<Snapshot>();
    private float clockOffset;

    private GameManager Game => GameManager.Instance;

    public static OnlineGame GetOrCreate()
    {
        if (Instance == null)
        {
            GameObject holder = new GameObject("OnlineGame");
            DontDestroyOnLoad(holder);
            Instance = holder.AddComponent<OnlineGame>();
            Instance.CreateNetwork();
        }

        return Instance;
    }

    private void CreateNetwork()
    {
        // Keeps the match running when a player switches window
        Application.runInBackground = true;

        GameObject holder = new GameObject("NetworkManager");
        DontDestroyOnLoad(holder);
        UnityTransport transport = holder.AddComponent<UnityTransport>();
        network = holder.AddComponent<NetworkManager>();
        network.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            EnableSceneManagement = false,
            ConnectionApproval = true
        };

        network.ConnectionApprovalCallback = ApproveConnection;
        network.OnServerStarted += HandleStarted;
        network.OnClientStarted += HandleStarted;
        network.OnClientConnectedCallback += HandleConnected;
        network.OnClientDisconnectCallback += HandleDisconnected;
        network.OnTransportFailure += HandleConnectionLost;

        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        input?.Dispose();
        if (Instance == this) Instance = null;
    }

    // --- Hosting, joining, leaving ---

    public Task HostGame() => Connect(async () =>
    {
        SessionOptions options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
        session = await MultiplayerService.Instance.CreateSessionAsync(options);
    }, "Couldn't host");

    public Task JoinGame(string code) => Connect(async () =>
    {
        code = code.Trim().ToUpperInvariant();
        try
        {
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
        }
        catch (SessionException exception) when (exception.Error == SessionError.SessionConflict)
        {
            // The game closed without leaving, so the service still has us in there
            foreach (string id in await LobbyService.Instance.GetJoinedLobbiesAsync())
            {
                await LobbyService.Instance.RemovePlayerAsync(id, AuthenticationService.Instance.PlayerId);
            }

            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
        }
    }, "Couldn't join");

    private async Task Connect(Func<Task> connect, string failure)
    {
        if (Busy || Connected) return;

        Busy = true;
        cancelled = false;
        Error = "";
        Changed?.Invoke();

        try
        {
            await leaveTask;

            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }

            if (unleft != null)
            {
                if (unleft.IsMember) await unleft.LeaveAsync();
                unleft = null;
            }

            await connect();

            if (cancelled)
            {
                ISession abandoned = session;
                session = null;
                if (abandoned != null) await abandoned.LeaveAsync();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning(exception);
            if (!cancelled) Error = failure;
            session = null;
            if (Connected) ResetOnline();
            if (network != null && network.IsListening) network.Shutdown();
        }

        Busy = false;
        Changed?.Invoke();
    }

    public void Leave()
    {
        if (!leaving) leaveTask = LeaveSession();
    }

    private async Task LeaveSession()
    {
        leaving = true;
        if (Busy) cancelled = true;

        ISession old = session;
        session = null;
        bool wasPlaying = playing;
        ResetOnline();

        if (wasPlaying || SceneManager.GetActiveScene().name != "MainMenu") Game.LoadMainMenu();
        Changed?.Invoke();

        try
        {
            if (old != null) await old.LeaveAsync();
        }
        catch (Exception exception)
        {
            Debug.LogWarning(exception);
            unleft = old;
        }

        if (network != null && network.IsListening) network.Shutdown();
        leaving = false;
    }

    public void ClearError() => Error = "";

    private void ResetOnline()
    {
        Connected = false;
        playing = false;
        spawned = false;
        LocalSlot = -1;
        Array.Clear(Slots, 0, Slots.Length);
        ClearMatch();
        if (Game != null) Game.ClearLocalPlayers();
    }

    private void ClearMatch()
    {
        Array.Clear(players, 0, players.Length);
        decoys.Clear();
        decoyMasks.Clear();
        snapshots.Clear();
        input?.Dispose();
        input = null;
        command = default;
    }

    // --- Connections ---

    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        bool isSelf = request.ClientNetworkId == NetworkManager.ServerClientId;
        response.Approved = isSelf || (!playing && FreeSlot() >= 0);
        response.CreatePlayerObject = false;
    }

    private void HandleStarted()
    {
        CustomMessagingManager messages = network.CustomMessagingManager;
        messages.RegisterNamedMessageHandler("lobby", ReceiveLobby);
        messages.RegisterNamedMessageHandler("start", ReceiveStart);
        messages.RegisterNamedMessageHandler("state", ReceiveState);
        messages.RegisterNamedMessageHandler("effect", ReceiveEffect);
        messages.RegisterNamedMessageHandler("result", ReceiveResult);
        messages.RegisterNamedMessageHandler("pick", ReceivePick);
        messages.RegisterNamedMessageHandler("loaded", ReceiveLoaded);
        messages.RegisterNamedMessageHandler("input", ReceiveInput);
    }

    private void HandleConnected(ulong client)
    {
        if (!network.IsServer) return;

        int slot = FreeSlot();
        if (slot < 0) return;

        Slots[slot] = new Slot { used = true, client = client, mask = -1 };
        if (client == NetworkManager.ServerClientId)
        {
            LocalSlot = slot;
            Connected = true;
            Game.ClearLocalPlayers();
        }

        SendLobby();
    }

    private void HandleDisconnected(ulong client)
    {
        if (!network.IsServer || client == NetworkManager.ServerClientId)
        {
            HandleConnectionLost();
            return;
        }

        if (network.ShutdownInProgress || network.CustomMessagingManager == null) return;

        int slot = SlotOf(client);
        if (slot < 0 || leaving) return;

        Slots[slot] = default;
        if (playing && players[slot] != null) players[slot].Eliminate();
        SendLobby();
    }

    // The host left, or this computer's own connection dropped
    private void HandleConnectionLost()
    {
        if (leaving || !Connected) return;
        Error = "Disconnected";
        Leave();
    }

    private int FreeSlot() => Array.FindIndex(Slots, slot => !slot.used);

    private int SlotOf(ulong client) => Array.FindIndex(Slots, slot => slot.used && slot.client == client);

    private void SendToClients(string message, FastBufferWriter writer, NetworkDelivery delivery)
    {
        foreach (ulong client in network.ConnectedClientsIds)
        {
            if (client != NetworkManager.ServerClientId)
            {
                network.CustomMessagingManager.SendNamedMessage(message, client, writer, delivery);
            }
        }
    }

    private void SendToHost(string message, FastBufferWriter writer, NetworkDelivery delivery)
    {
        network.CustomMessagingManager.SendNamedMessage(message, NetworkManager.ServerClientId, writer, delivery);
    }

    // --- Lobby ---

    public bool CanStart
    {
        get
        {
            int count = 0;
            foreach (Slot slot in Slots)
            {
                if (!slot.used) continue;
                if (slot.mask < 0) return false;
                count++;
            }

            return IsHost && Connected && !playing && count >= 2;
        }
    }

    public void PickMask(int mask)
    {
        if (!Connected || playing) return;

        if (IsHost)
        {
            SetMask(LocalSlot, mask);
            return;
        }

        using FastBufferWriter writer = new FastBufferWriter(8, Allocator.Temp);
        writer.WriteValueSafe(mask);
        SendToHost("pick", writer, NetworkDelivery.ReliableSequenced);
    }

    private void ReceivePick(ulong sender, FastBufferReader reader)
    {
        if (!network.IsServer) return;
        reader.ReadValueSafe(out int mask);
        SetMask(SlotOf(sender), mask);
    }

    // Each mask can only be worn by one player
    private void SetMask(int slot, int mask)
    {
        if (slot < 0 || playing || mask < 0 || mask >= Game.playerPrefabArray.Length) return;

        foreach (Slot other in Slots)
        {
            if (other.used && other.mask == mask) return;
        }

        Slots[slot].mask = mask;
        SendLobby();
    }

    private void SendLobby()
    {
        foreach (ulong client in network.ConnectedClientsIds)
        {
            if (client == NetworkManager.ServerClientId) continue;

            int slot = SlotOf(client);
            if (slot < 0) continue;

            using FastBufferWriter writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe(slot);
            foreach (Slot entry in Slots)
            {
                writer.WriteValueSafe(entry.used);
                writer.WriteValueSafe(entry.mask);
            }
            network.CustomMessagingManager.SendNamedMessage("lobby", client, writer, NetworkDelivery.ReliableSequenced);
        }

        Changed?.Invoke();
    }

    private void ReceiveLobby(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer) return;

        reader.ReadValueSafe(out int slot);
        for (int i = 0; i < MaxPlayers; i++)
        {
            reader.ReadValueSafe(out Slots[i].used);
            reader.ReadValueSafe(out Slots[i].mask);
        }

        LocalSlot = slot;
        if (!Connected)
        {
            Connected = true;
            Game.ClearLocalPlayers();
        }
        Changed?.Invoke();
    }

    // --- Starting a match ---

    public void StartMatch()
    {
        if (!CanStart) return;

        matchId++;
        using (FastBufferWriter writer = new FastBufferWriter(8, Allocator.Temp))
        {
            writer.WriteValueSafe(matchId);
            SendToClients("start", writer, NetworkDelivery.ReliableSequenced);
        }

        BeginMatch();
    }

    private void ReceiveStart(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer) return;
        reader.ReadValueSafe(out matchId);
        BeginMatch();
    }

    private void BeginMatch()
    {
        ClearMatch();
        playing = true;
        spawned = false;
        Array.Clear(loaded, 0, loaded.Length);
        Array.Clear(commands, 0, commands.Length);
        Array.Clear(lastCommands, 0, lastCommands.Length);
        nextDecoy = MaxPlayers;

        PlayerData[] data = new PlayerData[MaxPlayers];
        for (int i = 0; i < MaxPlayers; i++)
        {
            data[i] = Slots[i].used ? MakePlayer(i, Slots[i].mask) : new PlayerData(-1, "", null);
        }

        Game.StartOnlineMatch(data);
    }

    private static PlayerData MakePlayer(int slot, int mask)
    {
        PlayerData player = new PlayerData(slot, "Online", null);
        player.charID = mask;
        player.characterData = OnlineMenu.GetCharacter(mask);
        return player;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Connected || !playing || scene.name != Game.gameSceneName) return;

        input = new OnlineInput(Game.playerPrefabArray[0].GetComponent<PlayerInput>().actions);

        if (IsHost)
        {
            loaded[LocalSlot] = true;
            StartCoroutine(SpawnWhenLoaded(matchId));
            return;
        }

        SpawnPlayers(true);

        using FastBufferWriter writer = new FastBufferWriter(8, Allocator.Temp);
        writer.WriteValueSafe(matchId);
        SendToHost("loaded", writer, NetworkDelivery.ReliableSequenced);
    }

    private void ReceiveLoaded(ulong sender, FastBufferReader reader)
    {
        if (!network.IsServer) return;
        reader.ReadValueSafe(out int match);
        int slot = SlotOf(sender);
        if (slot >= 0 && match == matchId) loaded[slot] = true;
    }

    // Nobody gets a head start on a slower computer
    private IEnumerator SpawnWhenLoaded(int match)
    {
        float deadline = Time.unscaledTime + LoadTimeout;
        while (Time.unscaledTime < deadline && !EveryoneLoaded()) yield return null;

        if (!playing || match != matchId) yield break;

        SpawnPlayers(false);

        // Presses made while waiting don't count
        commands[LocalSlot] = command;
        Array.Copy(commands, lastCommands, MaxPlayers);
        spawned = true;

        // Someone may have left while the others were loading. Wait for Start to hand out lives first.
        yield return null;
        PlayerData[] data = Game.GetPlayerData();
        for (int i = 0; i < MaxPlayers && playing; i++)
        {
            if (data[i].playerIndex != -1 && !Slots[i].used) players[i].Eliminate();
        }
    }

    private bool EveryoneLoaded()
    {
        for (int i = 0; i < MaxPlayers; i++)
        {
            if (Slots[i].used && !loaded[i]) return false;
        }

        return true;
    }

    private void SpawnPlayers(bool puppets)
    {
        CharacterParentClass[] created = PlayerSpawn.Instance.SpawnOnlinePlayers(Game.GetPlayerData(), Game.playerPrefabArray, puppets);
        Array.Copy(created, players, MaxPlayers);
    }

    // --- During a match ---

    private void Update()
    {
        if (!playing) return;

        if (CommandSource != null)
        {
            command = CommandSource();
        }
        else if (input != null && LocalSlot >= 0)
        {
            command = input.Read(players[LocalSlot]);
        }

        if (!IsHost) ShowSnapshots();
    }

    private void FixedUpdate()
    {
        if (!playing || network == null || !network.IsListening) return;

        if (IsHost)
        {
            if (!spawned) return;

            commands[LocalSlot] = command;
            for (int i = 0; i < MaxPlayers; i++) ApplyCommand(i);
        }

        if (!playing || Time.unscaledTime < nextSend) return;
        nextSend = Time.unscaledTime + SendInterval;

        if (IsHost) SendState();
        else SendInput();
    }

    private void ApplyCommand(int slot)
    {
        CharacterParentClass player = players[slot];
        PlayerCommand current = commands[slot];
        PlayerCommand last = lastCommands[slot];
        lastCommands[slot] = current;

        if (player == null || !player.gameObject.activeSelf) return;

        player.SetMove(current.move);
        player.SetLook(current.look);
        if (current.attacks != last.attacks) player.TryAttack();
        if (current.specials != last.specials) player.TrySpecial();
    }

    private void SendInput()
    {
        using FastBufferWriter writer = new FastBufferWriter(32, Allocator.Temp);
        writer.WriteValueSafe(matchId);
        writer.WriteValueSafe(command.move);
        writer.WriteValueSafe(command.look);
        writer.WriteValueSafe(command.attacks);
        writer.WriteValueSafe(command.specials);
        SendToHost("input", writer, NetworkDelivery.UnreliableSequenced);
    }

    private void ReceiveInput(ulong sender, FastBufferReader reader)
    {
        if (!network.IsServer || !playing) return;

        reader.ReadValueSafe(out int match);
        PlayerCommand received = new PlayerCommand();
        reader.ReadValueSafe(out received.move);
        reader.ReadValueSafe(out received.look);
        reader.ReadValueSafe(out received.attacks);
        reader.ReadValueSafe(out received.specials);

        int slot = SlotOf(sender);
        if (slot < 0 || match != matchId) return;

        // Never trust another computer's numbers
        if (!IsFinite(received.move)) received.move = Vector2.zero;
        if (!IsFinite(received.look)) received.look = Vector2.zero;
        received.move = Vector2.ClampMagnitude(received.move, 1f);
        received.look = received.look.normalized;
        commands[slot] = received;
    }

    private static bool IsFinite(Vector2 value) => float.IsFinite(value.x) && float.IsFinite(value.y);

    private void SendState()
    {
        using FastBufferWriter writer = new FastBufferWriter(512, Allocator.Temp, 4096);

        expired.Clear();
        foreach (KeyValuePair<byte, CharacterParentClass> decoy in decoys)
        {
            if (decoy.Value == null) expired.Add(decoy.Key);
        }
        foreach (byte id in expired)
        {
            decoys.Remove(id);
            decoyMasks.Remove(id);
        }

        int count = decoys.Count;
        foreach (CharacterParentClass player in players)
        {
            if (player != null) count++;
        }

        writer.WriteValueSafe(matchId);
        writer.WriteValueSafe(Time.unscaledTime);
        writer.WriteValueSafe((byte)count);

        for (int i = 0; i < MaxPlayers; i++)
        {
            if (players[i] != null) players[i].ReadState((byte)i, 0).Write(writer);
        }
        foreach (KeyValuePair<byte, CharacterParentClass> decoy in decoys)
        {
            decoy.Value.ReadState(decoy.Key, decoyMasks[decoy.Key]).Write(writer);
        }

        SendToClients("state", writer, NetworkDelivery.UnreliableSequenced);
    }

    private void ReceiveState(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer || !playing) return;

        reader.ReadValueSafe(out int match);
        if (match != matchId) return;

        Snapshot snapshot = new Snapshot();
        reader.ReadValueSafe(out snapshot.time);
        reader.ReadValueSafe(out byte count);
        for (int i = 0; i < count; i++) snapshot.states.Add(CharacterState.Read(reader));

        float offset = snapshot.time - Time.unscaledTime;
        clockOffset = snapshots.Count == 0 || offset > clockOffset ? offset : Mathf.Lerp(clockOffset, offset, 0.05f);
        snapshots.Add(snapshot);
    }

    // Draws slightly in the past so there is always a next position to move towards
    private void ShowSnapshots()
    {
        if (snapshots.Count == 0 || players[LocalSlot] == null) return;

        float now = Time.unscaledTime + clockOffset - ViewDelay;
        while (snapshots.Count > 2 && snapshots[1].time <= now) snapshots.RemoveAt(0);

        Snapshot from = snapshots[0];
        Snapshot to = snapshots.Count > 1 ? snapshots[1] : from;
        float t = to.time > from.time ? Mathf.Clamp01((now - from.time) / (to.time - from.time)) : 1f;

        expired.Clear();
        expired.AddRange(decoys.Keys);

        foreach (CharacterState target in to.states)
        {
            CharacterState state = target;
            int before = from.states.FindIndex(other => other.id == target.id);
            if (before >= 0) state = CharacterState.Blend(from.states[before], target, t);

            CharacterParentClass character;
            if (state.id < MaxPlayers)
            {
                character = players[state.id];
            }
            else if (!decoys.TryGetValue(state.id, out character))
            {
                character = SpawnDecoyPuppet(state);
                decoys[state.id] = character;
            }

            expired.Remove(state.id);
            if (character != null) character.ShowState(state);
        }

        foreach (byte id in expired)
        {
            if (decoys[id] != null) Destroy(decoys[id].gameObject);
            decoys.Remove(id);
        }
    }

    private CharacterParentClass SpawnDecoyPuppet(CharacterState state)
    {
        if (state.mask >= Game.playerPrefabArray.Length) return null;

        return CharacterParentClass.SpawnWithoutInput(Game.playerPrefabArray[state.mask], state.position, decoy =>
        {
            decoy.IsDecoy = true;
            decoy.IsPuppet = true;
        });
    }

    // --- Things that happen once, told to everyone by the host ---

    public static void ReportDecoy(CharacterParentClass decoy, GameObject prefab)
    {
        if (!IsOnline || !Instance.IsHost) return;

        int mask = Array.IndexOf(Instance.Game.playerPrefabArray, prefab);
        if (mask < 0) return;

        byte id = Instance.nextDecoy;
        Instance.nextDecoy = id == byte.MaxValue ? (byte)MaxPlayers : (byte)(id + 1);
        Instance.decoys[id] = decoy;
        Instance.decoyMasks[id] = (byte)mask;
    }

    public static void ReportEffect(CharacterParentClass character, CharacterEffect effect)
    {
        if (!IsOnline || !Instance.IsHost || !Instance.playing) return;

        int slot = Array.IndexOf(Instance.players, character);
        foreach (KeyValuePair<byte, CharacterParentClass> decoy in Instance.decoys)
        {
            if (decoy.Value == character) slot = decoy.Key;
        }
        if (slot < 0) return;

        using FastBufferWriter writer = new FastBufferWriter(16, Allocator.Temp);
        writer.WriteValueSafe(Instance.matchId);
        writer.WriteValueSafe((byte)slot);
        writer.WriteValueSafe((byte)effect);
        Instance.SendToClients("effect", writer, NetworkDelivery.ReliableSequenced);
    }

    private void ReceiveEffect(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer || !playing) return;

        reader.ReadValueSafe(out int match);
        reader.ReadValueSafe(out byte slot);
        reader.ReadValueSafe(out byte effect);

        CharacterParentClass character;
        if (slot < MaxPlayers) character = players[slot];
        else decoys.TryGetValue(slot, out character);

        if (match == matchId && character != null && character.gameObject.activeSelf)
        {
            character.PlayEffect((CharacterEffect)effect);
        }
    }

    public static void ReportResult(PlayerData[] positions)
    {
        if (!IsOnline || !Instance.IsHost) return;

        using (FastBufferWriter writer = new FastBufferWriter(64, Allocator.Temp))
        {
            writer.WriteValueSafe(Instance.matchId);
            foreach (PlayerData position in positions)
            {
                writer.WriteValueSafe(position.playerIndex);
                writer.WriteValueSafe(position.charID);
            }
            Instance.SendToClients("result", writer, NetworkDelivery.ReliableSequenced);
        }

        Instance.FinishMatch();
        Instance.SendLobby();
    }

    private void ReceiveResult(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer || !playing) return;

        reader.ReadValueSafe(out int match);
        if (match != matchId) return;

        PlayerData[] positions = new PlayerData[MaxPlayers];
        for (int i = 0; i < MaxPlayers; i++)
        {
            reader.ReadValueSafe(out int slot);
            reader.ReadValueSafe(out int mask);
            positions[i] = slot >= 0 ? MakePlayer(slot, mask) : new PlayerData(-1, "", null);
        }

        FinishMatch();
        Game.ShowOnlineResult(positions);
    }

    // Everyone stays connected and picks a mask again
    private void FinishMatch()
    {
        playing = false;
        spawned = false;
        ClearMatch();
        for (int i = 0; i < MaxPlayers; i++) Slots[i].mask = -1;
    }
}
