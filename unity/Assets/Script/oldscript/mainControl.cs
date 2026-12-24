using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class mainControl : MonoBehaviour
{

    public float L1_lorf;
    public float L2_uord;
    public float L3_uord;

    //public float L4_forb;
    //public float L5_uord;
    public float L6_forb;

    public GameObject Link1;
    public GameObject Link2;
    public GameObject Link3;

    //public GameObject Link4;
    //public GameObject Link5;
    public GameObject Link6;
    // Start is called before the first frame update
    void Start()
    {
        controlL1 L1 = Link1.GetComponent<controlL1>();
        controlL2 L2 = Link2.GetComponent<controlL2>();
        controlL3 L3 = Link3.GetComponent<controlL3>();
        //controlL4 L4 = Link4.GetComponent<controlL4>();
        //controlL5 L5 = Link5.GetComponent<controlL5>();
        controlL6 L6 = Link6.GetComponent<controlL6>();
        L1.L1_speed_lorf = L1_lorf;
        L2.L2_speed_uord = L2_uord;
        L3.L3_speed_uord = L3_uord;
        //L4.L4_speed_forb = L4_forb;
        //L5.L5_speed_uord = L4_uord;
        
        L6.L6_speed_forb = L6_forb;

    }
    
    // Update is called once per frame
    void Update()
    {

      

    }
}
