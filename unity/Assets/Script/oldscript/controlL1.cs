using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class controlL1 : MonoBehaviour
{
    public float L1_speed_lorf;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        float angle=L1_speed_lorf*Time.deltaTime;
        this.transform.Rotate(0,0,angle,Space.Self);
    }
}