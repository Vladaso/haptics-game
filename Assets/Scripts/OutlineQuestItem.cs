using UnityEngine;
using System.Collections.Generic;
public class OutlineQuestItem : MonoBehaviour
{
    [SerializeField]
    public List<GameObject> branches;
    public GameObject[] rocks;

    public GameObject[] bushes;

   

    public void OutlineObjects(Quest quest) {
        switch (quest.id) {
            case "quest_stone":
                foreach (GameObject rock in rocks) {
                    OutlineLoop(rock);
                }
                break;
            case "quest_wood":
                foreach (GameObject branch in branches) {
                    OutlineLoop(branch);
                } 
                break;
            case "quest_berries":                
                foreach (GameObject bush in bushes) 
                {
                    OutlineLoop(bush);  
                }
                break;
        }
    }
    public void RemoveOutlineObjects(Quest quest) {
        switch (quest.id) {
            case "quest_stone":
                foreach (GameObject rock in rocks) {
                    if (rock != null) {
                        RemoveOutline(rock);
                    }
                }
                break;
            case "quest_wood":
                foreach (GameObject branch in branches) {
                    if (branch != null) {
                        RemoveOutline(branch);
                    }
                } 
                break;

            case "quest_berries":                
                foreach (GameObject bush in bushes) 
                {
                    if (bush != null) {
                        RemoveOutline(bush);
                    }
                }
                break;
        }
    }
    void OutlineLoop(GameObject obj) {
        var outline = obj.AddComponent<Outline>();

        outline.OutlineMode = Outline.Mode.OutlineAll;
        outline.OutlineColor = Color.yellow;
        outline.OutlineWidth = 10f;
    }
    void RemoveOutline(GameObject obj) {
        var outline = obj.GetComponent<Outline>();
        if (outline != null) {
            Destroy(outline);
        }
    }
}