using System.Collections.Generic;
using UnityEngine;
using System.Collections;
using UnityEngine.Serialization;

public class ButtonPress : MonoBehaviour
{
    public Animator animator;
    public ImageProcessor imageProcessor;
    
    public string parameterName = "isDown";
    public int Num;
    
    private void OnTriggerEnter(Collider other)
    {
        bool isHand = other.CompareTag("LeftHand") || other.CompareTag("RightHand");
        if (!isHand || imageProcessor == null || imageProcessor.isProcessing) return;

        if (Num == 1) imageProcessor.SaveAndUploadImage();
        else imageProcessor.drawTexture.newTexture();

        if (animator != null)
        {
            animator.SetBool(parameterName, true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("LeftHand") || other.CompareTag("RightHand"))
        {
            // Не отпускаем кнопку, пока сервер обрабатывает изображение:
            // её поднимет BellProcessingIndicator, когда загрузка завершится.
            if (imageProcessor != null && imageProcessor.isProcessing) return;

            if (animator != null)
            {
                animator.SetBool(parameterName, false);
            }
        }
    }
}
