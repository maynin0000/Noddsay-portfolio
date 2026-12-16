using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Noddsay.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>One team's independent, in-memory result album. Capture remains owned by the shared camera service.</summary>
    public sealed class ResultTeamMediaView : MonoBehaviour
    {
        public int teamIndex;
        public RawImage picture;
        public TMP_Text page, empty;
        public Button previous, next, save;
        private readonly List<Memory> memories = new List<Memory>();
        private CameraMotionSource cameraSource;
        private HighlightPlayer player;
        private int index, generation;
        private bool saving;
        public int Count => memories.Count;
        public int SelectedIndex => index;
        public event Action<string> Saved;
        private sealed class Memory
        {
            public bool highlight;
            public Texture2D photo;
        }
        private void Awake()
        {
            previous.onClick.AddListener(() => Select(index - 1));
            next.onClick.AddListener(() => Select(index + 1));
            save.onClick.AddListener(Save);
        }
        public void Populate(CameraMotionSource source, IReadOnlyList<Texture2D> photos, IReadOnlyList<int> photoTeams)
        {
            Clear();
            cameraSource = source;
            // The shared camera owns recording, team crop/mirroring, replay textures and MP4 encoding.
            player = cameraSource ? cameraSource.PlayHighlight(teamIndex) : null;
            if (player && player.Texture) memories.Add(new Memory { highlight = true });
            if (photos != null && photoTeams != null)
                for (int i = 0; i < Mathf.Min(photos.Count, photoTeams.Count); i++)
                    if (photoTeams[i] == teamIndex && photos[i]) memories.Add(new Memory { photo = photos[i] });
            Select(0);
        }
        public void Select(int value)
        {
            index = Mathf.Clamp(value, 0, Mathf.Max(0, Count - 1));
            picture.gameObject.SetActive(Count > 0); empty.gameObject.SetActive(Count == 0);
            if (Count > 0)
            {
                var item = memories[index];
                if (item.highlight)
                {
                    if (!player || !player.IsPlaying) player = cameraSource ? cameraSource.PlayHighlight(teamIndex) : null;
                    if (!player || !player.Texture)
                    {
                        // The source may have reset since the result opened. Keep photographs usable.
                        ReleasePlayer(); memories.RemoveAt(index); Select(index); return;
                    }
                    picture.texture = player.Texture;
                }
                else { ReleasePlayer(); picture.texture = item.photo; }
                Fit(picture.texture);
            }
            else ReleasePlayer();
            RefreshControls();
        }
        private void Fit(Texture texture)
        {
            if (!texture || !picture || !picture.transform.parent) return;
            var bounds = ((RectTransform)picture.transform.parent).rect.size;
            float aspect = texture.width / (float)Mathf.Max(1, texture.height);
            picture.rectTransform.sizeDelta = new Vector2(Mathf.Min(bounds.x, bounds.y * aspect), Mathf.Min(bounds.y, bounds.x / aspect));
            picture.rectTransform.anchoredPosition = Vector2.zero;
        }
        private void RefreshControls()
        {
            page.text = Count == 0 ? "0 / 0" : (index + 1) + " / " + Count;
            previous.interactable = index > 0; next.interactable = index + 1 < Count;
            save.interactable = Count > 0 && !saving;
        }
        private void Update()
        {
            if (!player || index >= Count || !memories[index].highlight) return;
            // Resolution changes can replace the source's RenderTexture between clips.
            if (picture.texture != player.Texture) { picture.texture = player.Texture; Fit(picture.texture); }
        }
        private void OnRectTransformDimensionsChange() { if (picture) Fit(picture.texture); }
        private async void Save() => await SaveAsync(Path.Combine(Application.persistentDataPath, "NodleihiMemories"));
        public async Task<string> SaveAsync(string directory)
        {
            if (Count == 0 || saving) return null;
            var item = memories[index]; int version = generation;
            saving = true; RefreshControls();
            try
            {
                string path;
                if (item.highlight)
                {
                    var completion = new TaskCompletionSource<string>();
                    if (cameraSource) cameraSource.SaveHighlight(teamIndex, saved => completion.TrySetResult(saved));
                    else completion.TrySetResult(null);
                    path = await completion.Task;
                    if (string.IsNullOrEmpty(path)) throw new IOException(HighlightSaver.LastError ?? "하이라이트를 저장하지 못했어요.");
                }
                else
                {
                    Directory.CreateDirectory(directory);
                    path = Path.Combine(directory, "team" + (teamIndex + 1) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                    var bytes = item.photo.EncodeToPNG(); await Task.Run(() => File.WriteAllBytes(path, bytes));
                }
                if (this && version == generation) Saved?.Invoke((teamIndex + 1) + "팀 추억을 저장했어요.");
                return path;
            }
            catch (Exception error)
            {
                Debug.LogWarning(error.Message);
                if (this && version == generation) Saved?.Invoke("저장하지 못했어요. 저장 공간을 확인해 주세요.");
                return null;
            }
            finally { if (this && version == generation) { saving = false; RefreshControls(); } }
        }
        public void Clear()
        {
            generation++; saving = false; ReleasePlayer(); cameraSource = null; memories.Clear(); index = 0;
            if (picture) picture.gameObject.SetActive(false);
            if (empty) empty.gameObject.SetActive(true);
            if (page) RefreshControls();
        }
        private void ReleasePlayer()
        {
            if (picture) picture.texture = null;
            // Stop only this album's player. The other team must keep playing.
            if (player) player.Stop();
            player = null;
        }
        private void OnDisable() => Clear();
        private void OnDestroy() => ReleasePlayer();
    }
}
