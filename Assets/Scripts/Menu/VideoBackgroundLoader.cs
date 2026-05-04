using UnityEngine;
using UnityEngine.Video;

public class VideoBackgroundLoader : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private Canvas canvas;

    private void Awake()
    {
        canvas.enabled = false;
        videoPlayer.prepareCompleted += OnVideoReady;
        videoPlayer.Prepare();
    }

    private void OnVideoReady(VideoPlayer vp)
    {
        canvas.enabled = true;
    }
}