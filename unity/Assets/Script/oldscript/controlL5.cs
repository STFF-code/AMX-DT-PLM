using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class controlL5 : MonoBehaviour
{
    public GameObject Link2;
    public GameObject Link3;

    controlL2 L2;
    controlL3 L3;
    //public float L5_speed_uord;
    // Start is called before the first frame update
    void Start()
    {
        L2=Link2.GetComponent<controlL2>();
        L3=Link3.GetComponent<controlL3>();
    }

    // Update is called once per frame
    void Update()
    {
        Vector3 angle=new Vector3(-90-L2.transform.localEulerAngles.x-L3.transform.localEulerAngles.x,0,0);
        this.transform.localEulerAngles=angle;
        //L5_speed_uord*Time.deltaTime;
    }
}