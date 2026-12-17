using UnityEngine;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// CurrencyManager – tracks the player's in-game coins / currency.
    /// Singleton; persists across scenes.
    /// GameManager.AddCurrency() delegates here.
    /// </summary>
    public class CurrencyManager : MonoBehaviour
    {
        public static CurrencyManager Instance { get; private set; }

        private const string PrefsKey = "PlayerCoins";

        public int CurrentCoins { get; private set; }
        public const int DefaultStartingMoney = 19200;

        // ── Events ─────────────────────────────────────────────────────────────────
        public System.Action<int> OnCoinsChanged;   // passes new total
        public System.Action<int, string> OnMoneyEarned; // passes delta + reason

        // ── Lifecycle ──────────────────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            CurrentCoins = PlayerPrefs.GetInt(PrefsKey, DefaultStartingMoney);
        }

        public static CurrencyManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<CurrencyManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }
            var go = new GameObject("CurrencyManager");
            var cm = go.AddComponent<CurrencyManager>();
            cm.CurrentCoins = PlayerPrefs.GetInt(PrefsKey, DefaultStartingMoney);
            Instance = cm;
            return Instance;
        }

        // ── Public API ─────────────────────────────────────────────────────────────

        public void AddCoins(int amount) => AddCoins(amount, null);

        public void AddCoins(int amount, string reason)
        {
            if (amount == 0) return;
            CurrentCoins = Mathf.Max(0, CurrentCoins + amount);
            PlayerPrefs.SetInt(PrefsKey, CurrentCoins);
            PlayerPrefs.Save();
            OnCoinsChanged?.Invoke(CurrentCoins);
            if (amount > 0 && !string.IsNullOrEmpty(reason))
                OnMoneyEarned?.Invoke(amount, reason);
            Debug.Log($"[CurrencyManager] +{amount} coins ({reason ?? "general"}). Total: {CurrentCoins}");
        }

        public bool SpendCoins(int amount)
        {
            if (CurrentCoins < amount)
            {
                Debug.Log($"[CurrencyManager] Not enough coins ({CurrentCoins}/{amount}).");
                return false;
            }
            AddCoins(-amount);
            return true;
        }

        public void ResetCoins()
        {
            CurrentCoins = 0;
            PlayerPrefs.SetInt(PrefsKey, 0);
            PlayerPrefs.Save();
            OnCoinsChanged?.Invoke(0);
        }
    }
}
