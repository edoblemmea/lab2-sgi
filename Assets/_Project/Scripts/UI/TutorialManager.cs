using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Espectros
{
    // Tutorial de los gestos antes de la primera ronda, y avisos la primera vez que aparece cada tipo de fantasma.
    // Cada paso se completa al hacer el gesto (o con su tecla en el editor) o, si no, al pasar el tiempo máximo.
    public class TutorialManager : MonoBehaviour
    {
        public static TutorialManager Instance { get; private set; }

        [SerializeField] TMP_Text tutorialText;

        public bool Done { get; private set; }

        class Step
        {
            public string title;
            public string text;
            public string editorKey;        // tecla en el editor (en el casco no se muestra)
            public Func<bool> autoComplete; // condición que se comprueba cada frame (opcional)
        }

        readonly List<Step> steps = new List<Step>();
        readonly HashSet<GhostType> hintedTypes = new HashSet<GhostType>();
        int current = -1;
        float stepStart, hintUntil;
        bool stepDone;
        Action onFinished;
        GameSettings settings;
        Flashlight flashlight;
        float flashlightOnTime;

        void Awake() => Instance = this;

        void Start()
        {
            settings = GameSettings.Instance;
            flashlight = FindAnyObjectByType<Flashlight>();
            if (tutorialText != null && current < 0) tutorialText.text = "";

            if (BallThrower.Instance != null) BallThrower.Instance.Thrown += () => CompleteIf(1);
            if (Sonar.Instance != null) Sonar.Instance.Fired += () => CompleteIf(2);
            var menu = FindAnyObjectByType<WristMenu>();
            if (menu != null) menu.Opened += () => CompleteIf(3);
            if (GhostSpawner.Instance != null) GhostSpawner.Instance.GhostSpawned += OnGhostSpawned;
        }

        public void Begin(Action finished)
        {
            onFinished = finished;
            steps.Clear();
            // La pintura no está aquí: se explica cuando aparece el primer fantasma invisible
            steps.Add(new Step
            {
                title = "LINTERNA", text = "Abre la mano derecha con la palma hacia delante", editorKey = "mantén F",
                autoComplete = () => flashlightOnTime > 1f,
            });
            steps.Add(new Step { title = "PELOTA", text = "Coge una pelota de un mueble, mira al + y lánzala", editorKey = "acércate a una y pulsa B" });
            steps.Add(new Step { title = "SONAR", text = "Da una palmada para ver a los fantasmas tras los muebles", editorKey = "C" });
            steps.Add(new Step { title = "MENÚ", text = "Gira la mano izquierda y mírate la muñeca", editorKey = "M" });
            current = -1;
            NextStep();
        }

        void CompleteIf(int stepIndex)
        {
            if (current == stepIndex) stepDone = true;
        }

        void NextStep()
        {
            current++;
            stepDone = false;
            stepStart = Time.time;
            flashlightOnTime = 0f;
            if (current >= steps.Count)
            {
                Done = true;
                current = -1;
                Show(Format("¡PREPARADA!", "Elimina a todos los fantasmas"), 3f);
                Debug.Log("[Espectros] Tutorial terminado");
                onFinished?.Invoke();
                return;
            }
            var st = steps[current];
            Show(Format(st.title, st.text, st.editorKey, $"{current + 1}/{steps.Count}"), float.MaxValue);
        }

        void Update()
        {
            if (current >= 0)
            {
                if (flashlight != null && flashlight.IsOn) flashlightOnTime += Time.deltaTime;
                var step = steps[current];
                if (step.autoComplete != null && step.autoComplete()) stepDone = true;
                // Pequeña pausa al completar para que se vea el cambio
                if (stepDone || Time.time - stepStart > settings.tutorialStepTimeout) NextStep();
            }
            else if (tutorialText != null && Time.time > hintUntil && tutorialText.text != "")
            {
                tutorialText.text = "";
            }
        }

        void OnGhostSpawned(GhostController g)
        {
            if (g.Type == null || string.IsNullOrEmpty(g.Type.hint) || !hintedTypes.Add(g.Type)) return;
            if (current >= 0) return; // no tapar el tutorial
            // Los avisos van como «TÍTULO|frase»
            string hint = g.Type.hint;
            int bar = hint.IndexOf('|');
            Show(bar > 0 ? Format(hint.Substring(0, bar), hint.Substring(bar + 1)) : hint, 6f);
        }

        // Mismo formato para todas las instrucciones: título en una línea y una frase corta debajo
        public static string Format(string title, string text, string editorKey = null, string counter = null)
        {
            // Tarjeta: paso en pequeño, título grande en verde ectoplasma y la frase en blanco, sobre fondo oscuro
            const string bg = "<mark=#0c0816c8 padding=\"40,40,14,14\">";
            string s = "";
            if (counter != null) s += $"{bg}<size=55%><color=#a9a3c9>PASO {counter}</color></size></mark>\n";
            s += $"{bg}<size=120%><color=#8dff9a>{title}</color></size></mark>\n";
            s += $"{bg}<size=85%><color=#ffffff>{text}</color></size></mark>";
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(editorKey)) s += $"\n<size=50%><color=#a9a3c9>(editor: {editorKey})</color></size>";
#endif
            return s;
        }

        void Show(string text, float seconds)
        {
            if (tutorialText != null) tutorialText.text = text;
            hintUntil = seconds == float.MaxValue ? float.MaxValue : Time.time + seconds;
        }

        // Para el menú: volver a ver el tutorial en la próxima partida
        public void ResetTutorial() => Done = false;
    }
}
