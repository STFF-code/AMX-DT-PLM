using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ControllerPCL : MonoBehaviour
{
    public GameObject BevelGear1;
    public GameObject BevelGear2;
    public GameObject Gear1;
    public GameObject Gear2;
    public GameObject Gear3;
    public GameObject Gear4;
    public float BevelSpeed = 20f;
    public float GearSpeed = 10f;
    void Start()
    {
        
    }

    void Update()
    {
        BevelGear1.transform.Rotate(0, 0, BevelSpeed * Time.deltaTime);
        BevelGear2.transform.Rotate(0, 0, -BevelSpeed * Time.deltaTime);
        Gear1.transform.Rotate(0, 0, -GearSpeed * Time.deltaTime);
        Gear2.transform.Rotate(0, 0, (GearSpeed * Time.deltaTime)/4.4f);
        Gear3.transform.Rotate(0, 0, -(GearSpeed * Time.deltaTime)*(85/814f));
        Gear4.transform.Rotate(0, 0, (GearSpeed * Time.deltaTime)*(85/814f));
    }
}
