using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class PlayerSpawn : MonoBehaviour
{

    public static PlayerSpawn Instance { get; private set; }

    int index = 0;
    [SerializeField] Transform[] spawnPositions;
    [SerializeField] PlayerUIManager specialBarManager;
    PlayerInputManager manager;

    PlayerData[] playerDatas;

    CharacterParentClass[] players;

    void Awake()
    {
        Instance = this;
    }

     void Start()
    {
        //manager = GetComponent<PlayerInputManager>();
        /*index = 0;
        manager.playerPrefab = players[index];*/
    }

    public CharacterParentClass[] SpawnPlayers(PlayerData[] playerDatas, GameObject[] characterPrefabs)
    {
        if(manager == null)
        {
            manager = GetComponent<PlayerInputManager>();
            manager.EnableJoining();
        } 

        this.playerDatas = playerDatas;

        players = new CharacterParentClass[playerDatas.Length];

        for (int i = 0; i < playerDatas.Length; i++)
        {
            PlayerData current = playerDatas[i];
            if (current.playerIndex != -1)
            {
                print($"Spawn player {current.playerIndex}");
                manager.playerPrefab = characterPrefabs[current.charID];
                manager.JoinPlayer(current.playerIndex, -1, current.controlScheme, current.devices);
            }
        }

        manager.DisableJoining();

        return players;
    }

    // Online, controls arrive over the network instead of from a controller on this computer
    public CharacterParentClass[] SpawnOnlinePlayers(PlayerData[] playerDatas, GameObject[] characterPrefabs, bool puppets)
    {
        GetComponent<PlayerInputManager>().DisableJoining();

        this.playerDatas = playerDatas;
        players = new CharacterParentClass[playerDatas.Length];

        for (int i = 0; i < playerDatas.Length; i++)
        {
            PlayerData current = playerDatas[i];
            if (current.playerIndex == -1) continue;

            players[i] = CharacterParentClass.SpawnWithoutInput(characterPrefabs[current.charID], spawnPositions[i].position, character =>
            {
                character.IsPuppet = puppets;
                character.SetPlayerData(current);
            });
            spawnPositions[i].gameObject.SetActive(false);
        }

        return players;
    }

    // The spawn furthest from everyone else, pulled in from the edge of the float
    public Vector2 GetRespawnPoint(CharacterParentClass respawning)
    {
        Vector2 center = Vector2.zero;
        foreach (Transform spawn in spawnPositions)
        {
            center += (Vector2)spawn.position / spawnPositions.Length;
        }

        CharacterParentClass[] others = FindObjectsByType<CharacterParentClass>(FindObjectsSortMode.None);
        Vector2 best = center;
        float bestDistance = -1f;

        foreach (Transform spawn in spawnPositions)
        {
            Vector2 point = Vector2.Lerp(spawn.position, center, 0.4f);
            float nearest = float.MaxValue;
            foreach (CharacterParentClass other in others)
            {
                if (other == respawning) continue;
                nearest = Mathf.Min(nearest, Vector2.Distance(point, other.transform.position));
            }

            if (nearest > bestDistance)
            {
                bestDistance = nearest;
                best = point;
            }
        }

        return best;
    }

    public void SwitchtoNextSpawnCharacter(PlayerInput input)
    {
        CharacterParentClass spawnedCharacter = input.gameObject.GetComponent<CharacterParentClass>();
        spawnedCharacter.SetPlayerData(playerDatas[input.playerIndex]);

        spawnedCharacter.transform.position = spawnPositions[input.playerIndex].position;
        spawnPositions[input.playerIndex].gameObject.SetActive(false);

        players[input.playerIndex] = spawnedCharacter;

        /*index++;

        //Stash the device that was used to spawn this character
        InputDevice device = input.GetDevice<InputDevice>();
        InputDevice[] devices = input.devices.ToArray();
        CharacterParentClass spawnedCharacter = input.gameObject.GetComponent<CharacterParentClass>();
        spawnedCharacter.controllerID = device.displayName == "Keyboard" || device.displayName == "Mouse" ? "Mouse" : "Controller";

        manager.playerPrefab = players[Mathf.Min(players.Count - 1, index)];*/
    }


    /*public Transform[] spawnPoints;
    private int PlayerSpawnCount;

    public void OnPlayerJoined(PlayerInput Control)
    {
        Control.transform.position = spawnPoints[PlayerSpawnCount].transform.position;
        if(PlayerSpawnCount == 0)
        {
          //  Control.GetComponent<PlayerController>().SwitchOnCamera();
        }
        PlayerSpawnCount++;
    }*/
}
