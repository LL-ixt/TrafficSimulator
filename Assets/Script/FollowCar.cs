using UnityEngine;

public class FollowCar : MonoBehaviour
{
    public Transform carTransform; // Kéo thả xe vào đây trong Inspector
    public Vector3 offset = new Vector3(0, 5, -10); // Khoảng cách từ camera đến xe
    void Start()
    {
        if (carTransform == null)
        {
            GameObject car = GameObject.FindGameObjectWithTag("Car");
            if (car != null)
                carTransform = car.transform;
        }
    }
    void LateUpdate()
    {
        if (carTransform != null)
        {
            // Cập nhật vị trí camera dựa trên vị trí của xe cộng với offset
            transform.position = carTransform.position + offset;
            // Luôn hướng camera về phía xe
            transform.LookAt(carTransform);
        }
    }
}