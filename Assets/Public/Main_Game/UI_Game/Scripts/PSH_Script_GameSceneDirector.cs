using System;
using UnityEngine;
using PSH;
using System.Collections; // DialogueUI 이벤트를 받기 위해


namespace PSH
{
    /// <summary>
    /// 게임 씬의 시작 시퀀스를 지휘합니다. (예: 인트로 애니메이션 -> 대사 시작 -> 메인 UI 켜기)
    /// </summary>
    public class PSH_Script_GameSceneDirector : MonoBehaviour
    {
        public static event Action<PSH_Script_DialogueUI> OpeningEyeEvt;
        public static event Action NoIntroStartEvt;

        [Header("Scene Objects")]
        [Tooltip("눈 뜨는 효과 오브젝트")]
        [SerializeField] private PSH_Script_EyeOpenEffect eyeOpenEffect;
        [SerializeField] private GameObject eyeopenOBJ;
        [Tooltip("게임 시작 후 켜질 메인 게임 캔버스 (HUD)")]

        [SerializeField]
        // 이 씬의 인트로가 이미 한 번 재생되었는지 확인하는 static 변수
        private static bool hasPlayedIntro = false;

        private CJS_TutorialDirector cjsTutorial;

        public static void ResetIntroFlag()
        {
            hasPlayedIntro = false;
            Debug.Log("[GameSceneDirector] 인트로 플래그 리셋 완료.");
        }

        private void OnEnable()
        {
            KHS_Script_ResetController.OnReset += CancelStartup;
            // 인트로 대사가 끝나는 타이밍을 알기 위해 구독
            PSH_Script_DialogueUI.DialogueEvt += HandleDialogueEvent;
        }

        private void OnDisable()
        {
            KHS_Script_ResetController.OnReset -= CancelStartup;
            PSH_Script_DialogueUI.DialogueEvt -= HandleDialogueEvent;
        }
        private void Awake()
        {
            cjsTutorial = UnityEngine.Object.FindFirstObjectByType<CJS_TutorialDirector>();
            // A fresh/retried game cannot simulate a frame before its first
            // banner and starter choice. The tutorial owns its own input gate.
            if (cjsTutorial == null) Time.timeScale = 0f;
        }

        private void CancelStartup()
        {
            StopAllCoroutines();
            // Eye opening uses unscaled time and normally restores timeScale.
            // Cancel it before an asynchronous retry can activate its new scene.
            if (eyeOpenEffect != null) eyeOpenEffect.StopAllCoroutines();
        }

        private void Start()
        {
            // The tutorial owns its introduction and camera steps. Do not play the
            // main game's Intro or share its one-time retry flag with the tutorial.
            if (cjsTutorial != null)
            {
                if (eyeOpenEffect) eyeOpenEffect.SetOpenImmediate();
                if (eyeopenOBJ) eyeopenOBJ.SetActive(false);
                return;
            }

            PSH_Script_DialogueUI dialogueUI = PSH_Script_DialogueUI.Instance;
            

            if (dialogueUI == null) Debug.LogError("GameSceneDirector: DialogueUI Instance 없음!");
            if (eyeOpenEffect == null) Debug.LogError("GameSceneDirector: EyeOpenEffect 할당 안됨!");

            if (hasPlayedIntro)
            {
                // --- [케이스 1] 인트로 스킵 (재시도 등) ---
                Debug.Log("[GameSceneDirector] Intro skipped; starting round-one presentation");

                // 1. 연출용 오브젝트 정리
                if (eyeOpenEffect)
                {
                    eyeOpenEffect.SetOpenImmediate();
                    eyeOpenEffect.gameObject.SetActive(false);
                    eyeopenOBJ.gameObject.SetActive(false);
                }


                // 3. 이벤트 전파
                StartCoroutine(StartWithoutIntro());
            }
            else
            {
                // --- [케이스 2] 인트로 재생 시작 ---
                Debug.Log("[GameSceneDirector] 인트로 시퀀스 시작");
                hasPlayedIntro = true;

                // 눈 뜨기 효과 시작 -> 완료되면 DialogueUI가 이어받음
                if (eyeOpenEffect)
                {
                    eyeOpenEffect.OnEyeOpenComplete += () => {
                        OpeningEyeEvt?.Invoke(dialogueUI);
                    };
                    eyeOpenEffect.BeginAnimation();
                }
            }
        }

        // DialogueUI로부터 대사가 끝났다는 신호를 받음
        private void HandleDialogueEvent(string cutsceneId)
        {
            // 인트로 대사가 끝났다면 메인 캔버스를 켭니다.
            if (cutsceneId == "Intro")
            {
                eyeopenOBJ.gameObject.SetActive(false);
            }
        }
    
        private IEnumerator StartWithoutIntro()
        {
            // All scene Start methods (including banner materials and cameras)
            // must finish before the single retry-start notification is sent.
            yield return null;
            NoIntroStartEvt?.Invoke();
        }
    }
}
