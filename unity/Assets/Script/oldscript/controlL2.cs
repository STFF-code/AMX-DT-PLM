using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class controlL2 : MonoBehaviour
{
    public float L2_speed_uord;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        float angle=L2_speed_uord*Time.deltaTime;
        this.transform.Rotate(angle,0,0,Space.Self);
    }
}