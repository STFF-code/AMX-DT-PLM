using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class controlL6 : MonoBehaviour
{
    public float L6_speed_forb;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        float angle=L6_speed_forb*Time.deltaTime;
        this.transform.Rotate(0,angle,0,Space.Self);
    }
}