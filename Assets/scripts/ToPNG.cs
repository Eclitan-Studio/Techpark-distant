using UnityEngine;
using System.Collections;
using System.IO;
using UnityEngine.Networking;
using UnityEngine.UI;
using System.Collections.Generic;

public class ImageProcessor : MonoBehaviour
{
    private string serverUrl = "https://superciliary-unconceived-oliver.ngrok-free.dev/process";
    private string statusUrl = "https://superciliary-unconceived-oliver.ngrok-free.dev/status/";
    private string outputUrl = "https://superciliary-unconceived-oliver.ngrok-free.dev/output/";
    public bool isProcessing = false;
    public RawImage targetImage;
    public DrawTexture drawTexture;

    [Header("Стиль обработки")]
    [Tooltip("auto — сервер сам подбирает стиль по рисунку; либо ключ: book | watercolor | oil | lowpoly")]
    public string style = "auto";

    public void SetStyle(string newStyle)
    {
        if (string.IsNullOrWhiteSpace(newStyle)) return;
        style = newStyle.Trim().ToLowerInvariant();
    }

    public void SaveAndUploadImage()
    {
        // Флаг ставится ДО запуска корутины: иначе звоночек можно звонить
        // много раз подряд, и каждая трель создаёт новую задачу в очереди.
        if (isProcessing) return;
        isProcessing = true;
        StartCoroutine(UploadImage());
    }

    private IEnumerator UploadImage()
    {
        if (DrawTexture.texture == null)
        {
            Debug.LogError("❌ DrawTexture.texture == null!");
            isProcessing = false;
            yield break;
        }

        Texture2D sourceTexture = DrawTexture.texture as Texture2D;
        if (sourceTexture == null)
        {
            Debug.LogError("❌ DrawTexture.texture must be a readable Texture2D.");
            isProcessing = false;
            yield break;
        }

        byte[] imageData = sourceTexture.EncodeToPNG();

        WWWForm form = new WWWForm();
        form.AddBinaryData("image", imageData, "image.png", "image/png");
        // Стиль обработки: пустая строка или "auto" — сервер сам подберёт манеру
        // по распознанному рисунку; иначе подставляется указанный пресет.
        if (!string.IsNullOrEmpty(style) && style != "auto")
        {
            form.AddField("style", style);
        }

        using (UnityWebRequest request = UnityWebRequest.Post(serverUrl, form))
        {
            request.SetRequestHeader("Accept", "application/json");

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("✅ Успешно отправлено!");

                // Пытаемся распарсить JSON
                string json = request.downloadHandler.text;

                string taskId = ParseJsonValue(json, "task_id");

                if (!string.IsNullOrEmpty(taskId))
                {
                    Debug.Log("🆔 Задача: " + taskId);
                    StartCoroutine(CheckStatus(taskId));
                }
                else
                {
                    Debug.LogError("❌ Не удалось распарсить task_id: " + json);
                    isProcessing = false;
                }
            }
            else
            {
                Debug.LogError("❌ Ошибка отправки: " + request.error);
                isProcessing = false;
            }
        }
    }

    private IEnumerator CheckStatus(string taskId)
    {
        // Faster first completion detection, with a modest cap to avoid needless polling.
        const float initialPollDelay = 0.75f;
        const float maxPollDelay = 2.5f;
        float pollDelay = initialPollDelay;

        while (true)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(statusUrl + taskId))
            {
                request.SetRequestHeader("Accept", "application/json");
                request.timeout = 15;
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    string response = request.downloadHandler.text;

                    if (response.Contains("\"status\":\"completed\""))
                    {
                        Debug.Log("✅ Обработка завершена!");
                        StartCoroutine(DownloadImage(taskId));
                        yield break;
                    }
                    else if (response.Contains("\"status\":\"error\""))
                    {
                        Debug.LogError("❌ Сервер вернул ошибку: " + response);
                        isProcessing = false;
                        yield break;
                    }
                    else
                    {
                        Debug.Log("⏳ Обработка еще продолжается...");
                    }
                }
                else
                {
                    Debug.LogError("❌ Ошибка при проверке статуса: " + request.error);
                    isProcessing = false;
                    yield break;
                }
            }

            // Realtime delay keeps polling alive even if the VR app pauses Time.timeScale.
            yield return new WaitForSecondsRealtime(pollDelay);
            pollDelay = Mathf.Min(pollDelay * 1.4f, maxPollDelay);
        }
    }

    private IEnumerator DownloadImage(string taskId)
    {
        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(outputUrl + taskId))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Texture2D processedTexture = DownloadHandlerTexture.GetContent(request);
                targetImage.texture = processedTexture;
                isProcessing = false;
                Debug.Log("✅ Изображение загружено!");
            }
            else
            {
                Debug.LogError("❌ Ошибка при загрузке изображения: " + request.error);
                isProcessing = false;
            }
        }
    }

    void Update()
    {
        // Только отладочная клавиша: рабочий сценарий — звоночек (ButtonPress, Num == 1).
        if (Input.GetKeyDown(KeyCode.E) && !isProcessing)
        {
            SaveAndUploadImage();
        }
        if (Input.GetKeyDown(KeyCode.K))
        {
            drawTexture.newTexture();
        }
    }

    // 🔹 Вспомогательный метод для простого парсинга JSON
    private string ParseJsonValue(string json, string key)
    {
        string pattern = $"\"{key}\":\"";
        int startIndex = json.IndexOf(pattern);
        if (startIndex == -1) return null;

        startIndex += pattern.Length;
        int endIndex = json.IndexOf("\"", startIndex);
        if (endIndex == -1) return null;

        return json.Substring(startIndex, endIndex - startIndex);
    }
}