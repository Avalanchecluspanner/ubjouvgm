using Game.Core;
using Game.Damage;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Characters
{
    /// <summary>
    /// Player status and death. While alive: a small readout of what the damage model is doing to you.
    /// On death the body stays a ragdoll in its own blood, the screen drains to red, and R restarts.
    /// </summary>
    public sealed class GameOverScreen : MonoBehaviour
    {
        [SerializeField] PlayerController player;
        [SerializeField] float fadeDelay = 1.5f;
        [SerializeField] float fadeTime = 2.5f;

        GameEventHandler<VitalStateChangedEvent> _onVital;
        CharacterHealth _health;
        Texture2D _white;
        GUIStyle _title, _body, _status;
        float _deathTime = -1f;
        float _downSince = -1f;
        DeathCause _cause;

        public bool IsGameOver => _deathTime >= 0f;

        void Awake()
        {
            _onVital = OnVitalStateChanged;
            _white = Texture2D.whiteTexture;
        }

        void Start()
        {
            if (player == null) player = PlayerController.Instance;
            if (player == null) return;
            _health = player.Health;
            _health.VitalStateChanged += _onVital;
        }

        void OnDestroy()
        {
            if (_health != null) _health.VitalStateChanged -= _onVital;
        }

        void OnVitalStateChanged(in VitalStateChangedEvent e)
        {
            if (e.Current != VitalState.Dead || IsGameOver) return;
            _deathTime = Time.unscaledTime;
            _cause = e.Cause;
        }

        void Update()
        {
            // Alive but unable to stand (both legs gone): offer a way out instead of leaving the player stuck.
            bool down = !IsGameOver && player != null && player.IsDown && player.Mobility <= 0f;
            _downSince = down ? (_downSince < 0f ? Time.unscaledTime : _downSince) : -1f;
            bool stuck = down && Time.unscaledTime - _downSince > 5f;
            if (!stuck && (!IsGameOver || Time.unscaledTime - _deathTime < fadeDelay)) return;
            if (GameInput.RestartPressed)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
        }

        void OnGUI()
        {
            if (_health == null) return;
            EnsureStyles();
            if (!IsGameOver)
            {
                DrawStatus();
                if (_downSince >= 0f && Time.unscaledTime - _downSince > 5f)
                    GUI.Label(new Rect(0f, Screen.height * 0.5f + 60f, Screen.width, 30f), "You cannot get up. Press R to restart", _body);
                return;
            }

            float t = Mathf.Clamp01((Time.unscaledTime - _deathTime - fadeDelay) / fadeTime);
            if (t <= 0f) return;
            GUI.color = new Color(0.22f, 0f, 0f, t * 0.82f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _white);

            GUI.color = new Color(1f, 1f, 1f, t);
            float cy = Screen.height * 0.5f;
            GUI.Label(new Rect(0f, cy - 110f, Screen.width, 90f), "YOU DIED", _title);
            GUI.Label(new Rect(0f, cy - 10f, Screen.width, 30f), DescribeCause(_cause), _body);
            GUI.Label(new Rect(0f, cy + 40f, Screen.width, 30f), "Press R to restart", _body);
            GUI.color = Color.white;
        }

        void DrawStatus()
        {
            string state = _health.State == VitalState.Alive ? "" : _health.State.ToString().ToUpperInvariant() + "   ";
            string legs = player.Mobility >= 0.99f ? "" : player.Mobility <= 0f ? "LEGS GONE   " : "LIMPING   ";
            float bleed = _health.TotalBleedRate;
            string text = $"{state}{legs}BLOOD {_health.BloodVolume01 * 100f:0}%" + (bleed > 0.5f ? $"   BLEEDING {bleed:0} ml/s" : "");
            GUI.color = bleed > 0.5f ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 1f, 1f, 0.8f);
            GUI.Label(new Rect(20f, Screen.height - 44f, 700f, 30f), text, _status);
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width * 0.5f - 6f, Screen.height * 0.5f - 12f, 24f, 24f), "+", _status);
        }

        static string DescribeCause(DeathCause cause)
        {
            switch (cause.Reason)
            {
                case DeathReason.BrainDestroyed: return "Shot through the brain";
                case DeathReason.Decapitated: return "Decapitated";
                case DeathReason.BloodLoss: return "Bled out";
                case DeathReason.OrganFailure: return $"{cause.Organ} destroyed";
                case DeathReason.VitalZoneDestroyed: return $"{cause.Region} destroyed";
                default: return "Killed";
            }
        }

        void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 72, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = new Color(0.75f, 0.04f, 0.04f);
            _body = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            _body.normal.textColor = new Color(0.9f, 0.85f, 0.85f);
            _status = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
        }
    }
}
