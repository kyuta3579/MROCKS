namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.UI;
    using Mrocks.Platform;

    /// <summary>
    /// 遮蔽モード（SOFT / HARD）のツールパネル切り替えと、文言の対応表。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ <c>AppRoot</c> を直接テストしないか:</b><see cref="Mrocks.App.Bootstrap.AppRoot"/> は
    /// <see cref="MonoBehaviour"/> で、EditMode では <c>Awake</c> が走らない（前提のシーン参照も無い）。
    /// そこで「モード × 成否 → 文言」という<b>判断の無い対応表</b>を
    /// <see cref="OcclusionModeLabel"/> へ切り出し、本番（<c>AppRoot</c> / <c>ToolPanelView</c>）と
    /// 同じ実装をここで固定する。
    /// </para>
    /// <para>
    /// <b>無限ループの固定が主目的:</b><c>AppRoot.SetOcclusionMode</c> は
    /// <c>ToolPanelView.SetOcclusionMode</c> を呼び返す。もし View 側が
    /// <c>isOn = ...</c>（通知あり）で書かれていると、イベント → AppRoot → View → イベント… と
    /// 回り続ける。<see cref="ToolPanelView.SetOcclusionMode"/> が発火しないことを明示的に固定する。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class OcclusionModeToggleTests
    {
        private GameObject _root;
        private ToolPanelView _panel;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("ToolPanelTest");
            _panel = _root.AddComponent<ToolPanelView>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        // ------------------------------------------------------------------
        // 文言（純関数）
        // ------------------------------------------------------------------

        /// <summary>成功時は「遮蔽: ソフト / ハード」。</summary>
        [Test]
        public void Describe_Applied_GivesModeName()
        {
            Assert.AreEqual("遮蔽: ソフト", OcclusionModeLabel.Describe(OcclusionMode.Soft, applied: true));
            Assert.AreEqual("遮蔽: ハード", OcclusionModeLabel.Describe(OcclusionMode.Hard, applied: true));
        }

        /// <summary>
        /// 失敗時（Simulator で深度が無い等）は「使えません」を出す。
        /// <b>例外ではない</b>ので、アプリは動き続ける前提の文言にする。
        /// </summary>
        [Test]
        public void Describe_NotApplied_TellsUnavailable()
        {
            string text = OcclusionModeLabel.Describe(OcclusionMode.Hard, applied: false);

            StringAssert.Contains("この環境では遮蔽を使えません", text);
            StringAssert.DoesNotContain("ハード", text, "効いていないのに『ハード』と名乗らない");
        }

        /// <summary><c>Off</c> は成否に関わらず「オフ」。切る操作は失敗しない。</summary>
        [Test]
        public void Describe_Off_AlwaysIsOff()
        {
            Assert.AreEqual("遮蔽: オフ", OcclusionModeLabel.Describe(OcclusionMode.Off, applied: false));
            Assert.AreEqual("遮蔽: オフ", OcclusionModeLabel.Describe(OcclusionMode.Off, applied: true));
        }

        // ------------------------------------------------------------------
        // トグルの構成
        // ------------------------------------------------------------------

        /// <summary>SOFT / HARD の 2 個だけ。既定は SOFT（<c>AppRoot._occlusionMode</c> と同じ）。</summary>
        [Test]
        public void Panel_HasTwoToggles_DefaultingToSoft()
        {
            Assert.AreEqual(2, _panel.OcclusionToggleCount, "SOFT / HARD の 2 択（Off は UI に出さない）");
            Assert.AreEqual(OcclusionMode.Soft, _panel.SelectedOcclusionMode);
            Assert.IsTrue(_panel.GetOcclusionToggle(0).isOn, "「ソフト」が選択済みで描画される");
            Assert.IsFalse(_panel.GetOcclusionToggle(1).isOn);
        }

        /// <summary>ラベルに「ソフト」「ハード」が入っている（どちらを選ぶか分かる）。</summary>
        [Test]
        public void Panel_ToggleLabels_NameTheMode()
        {
            Toggle soft = _panel.GetOcclusionToggle(0);
            Toggle hard = _panel.GetOcclusionToggle(1);

            Text softLabel = soft.GetComponentInChildren<Text>();
            Text hardLabel = hard.GetComponentInChildren<Text>();

            Assert.IsNotNull(softLabel);
            Assert.IsNotNull(hardLabel);
            StringAssert.Contains("ソフト", softLabel.text);
            StringAssert.Contains("ハード", hardLabel.text);
        }

        /// <summary>「ハード」を押すと <c>OcclusionModeChanged(Hard)</c> が 1 回流れる。</summary>
        [Test]
        public void Panel_HardToggle_RaisesModeChangedOnce()
        {
            OcclusionMode? reported = null;
            int raised = 0;
            _panel.OcclusionModeChanged += mode =>
            {
                reported = mode;
                raised++;
            };

            _panel.GetOcclusionToggle(1).isOn = true;

            Assert.AreEqual(1, raised, "1 押下 = 1 通知");
            Assert.AreEqual(OcclusionMode.Hard, reported);
            Assert.AreEqual(OcclusionMode.Hard, _panel.SelectedOcclusionMode);
        }

        /// <summary>
        /// <b><see cref="ToolPanelView.SetOcclusionMode"/> はイベントを発火しない。</b>
        /// ここが発火すると <c>AppRoot.SetOcclusionMode</c> → View → イベント → AppRoot… の無限ループになる。
        /// </summary>
        [Test]
        public void Panel_SetOcclusionMode_DoesNotRaiseEvent()
        {
            int raised = 0;
            _panel.OcclusionModeChanged += _ => raised++;

            _panel.SetOcclusionMode(OcclusionMode.Hard);

            Assert.AreEqual(0, raised, "同期でイベントを発火しない（SetIsOnWithoutNotify）");
            Assert.AreEqual(OcclusionMode.Hard, _panel.SelectedOcclusionMode);
            Assert.IsTrue(_panel.GetOcclusionToggle(1).isOn, "表示は切り替わる");
            Assert.IsFalse(_panel.GetOcclusionToggle(0).isOn);
        }

        /// <summary>
        /// <c>Off</c> は UI に無いので表示を変えない（コードからのみの状態）。
        /// </summary>
        [Test]
        public void Panel_SetOff_KeepsSelection()
        {
            _panel.SetOcclusionMode(OcclusionMode.Hard);

            int raised = 0;
            _panel.OcclusionModeChanged += _ => raised++;

            _panel.SetOcclusionMode(OcclusionMode.Off);

            Assert.AreEqual(0, raised);
            Assert.AreEqual(OcclusionMode.Hard, _panel.SelectedOcclusionMode, "Off は 2 択で表現できない");
            Assert.IsTrue(_panel.GetOcclusionToggle(1).isOn, "嘘のチェックを付けない");
        }

        /// <summary>
        /// 片方を選んでも<b>もう片方が勝手に OFF にならない</b>（<see cref="ToggleGroup"/> を使わない理由）。
        /// </summary>
        [Test]
        public void Panel_Toggles_DoNotDisturbEachOther()
        {
            _panel.SetOcclusionMode(OcclusionMode.Hard);

            // 「ソフト」を押した = 切り替え要求。このとき「ハード」の isOn は触らない。
            Toggle soft = _panel.GetOcclusionToggle(0);
            Toggle hard = _panel.GetOcclusionToggle(1);

            soft.isOn = true;

            Assert.IsTrue(soft.isOn);
            Assert.IsTrue(hard.isOn, "グループではないので他方は OFF にならない");
        }

        // ------------------------------------------------------------------
        // レイアウト
        // ------------------------------------------------------------------

        /// <summary>既存要素（グリッド / 原点 / 保存 / 終了）が残っていること。</summary>
        [Test]
        public void Panel_KeepsExistingElements()
        {
            Assert.IsNotNull(_panel.GridToggle, "グリッド表示のトグルが消えていない");

            string[] names = { "ResetOriginButton", "SaveButton", "LeaveButton", "QuitButton" };
            for (int i = 0; i < names.Length; i++)
            {
                Assert.IsNotNull(
                    FindDeep(_root.transform, names[i]),
                    $"{names[i]} が消えている（遮蔽トグルの追加でレイアウトを壊した）");
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name) return all[i];
            }

            return null;
        }
    }
}
