using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Rendering.DebugUI;

public class PlayerUI : MonoBehaviour
{
    [SerializeField] TMP_Text characterNameText;
    [SerializeField] TMP_Text playerNumText;
    [SerializeField] Image maskSprite;
    [SerializeField] Slider specialBar;
    [SerializeField] Image knockedOutSprite;
    [SerializeField] Image readySpecial;
    [SerializeField] GameObject[] playerNums;
    [SerializeField] GameObject[] characterNames;



    public int playerID = -1;

    private readonly List<GameObject> lifeIcons = new List<GameObject>();

    public void InitSpecialBar(int playerID, CharacterData data)
    {
        //characterNameText.text = data.characterName;
        maskSprite.sprite = data.maskSprite;
        specialBar.value = 0;

        this.playerID = playerID;
        //playerNumText.text = (playerID + 1).ToString();

        for (int i = 0; i < playerNums.Length; i++)
        {
            playerNums[i].SetActive(false);
        }
        playerNums[playerID].SetActive(true);

        for (int i = 0; i < characterNames.Length; i++)
        {
            characterNames[i].SetActive(false);
        }
        characterNames[data.characterID].SetActive(true);

        knockedOutSprite.enabled = false;
    }

    public void SetSpecialBar(float value)
    {
        specialBar.value = value;
    }

    // One small mask per life left
    public void SetLives(int lives)
    {
        while (lifeIcons.Count < lives)
        {
            GameObject icon = new GameObject("Life", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(maskSprite.transform, false);

            Image image = icon.GetComponent<Image>();
            image.sprite = maskSprite.sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;

            float size = maskSprite.rectTransform.rect.width * 0.19f;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(lifeIcons.Count * size, -22f); // Just under the special bar
            lifeIcons.Add(icon);
        }

        for (int i = 0; i < lifeIcons.Count; i++)
        {
            lifeIcons[i].SetActive(i < lives);
        }
    }

    public void Knockout()
    {
        knockedOutSprite.enabled = true;
      

        //can add more knockout visuals here
    }
   

    public void IsReady(float amount, float Max)
    {
        if (amount >= Max)
        {
           readySpecial.enabled = true;
        }
        else
        {
            readySpecial.enabled = false;
            
        }
    }
}
