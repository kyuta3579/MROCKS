namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.UI;
    using Mrocks.Core.Session;

    /// <summary>
    /// 状態機械の操作が <see cref="ConfirmDecisionApplier"/> に一本化されていること（レビュー指摘 FIX-C）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b><c>Runtime/</c> 配下で
    /// <c>ResolveConfirm</c> / <c>CancelConfirm</c> / <c>ApproveResetOrigin</c> /
    /// <c>ApproveRestoreAutosave</c> / <c>DeclineRestoreAutosave</c> を呼んでよいのは
    /// <see cref="ConfirmDecisionApplier"/> と <see cref="AppStateMachine"/>（定義側）だけ。
    /// </para>
    /// <para>
    /// <b>なぜ必要か:</b><c>AppRoot.OnConfirmCancel</c> が <c>_stateMachine.CancelConfirm()</c> を
    /// 直接呼んでいた。現状の挙動は同じだが、将来「キャンセル時の後処理」を Applier に足したとき、
    /// この経路だけが抜ける（B-1 と同じ「本番経路に穴」の作り方）。
    /// </para>
    /// <para>
    /// <b>ソースを読むテストであることについて:</b>「直接呼びが無い」ことは型では表現できない
    /// （<c>AppStateMachine</c> のメソッドは public で、どのクラスからも呼べる）。
    /// <b>ソースの走査でしか固定できない</b>ので、ここでは <c>Runtime/</c> の <c>.cs</c> を読む。
    /// パスは <c>Application.dataPath</c> から引く（テストの作業ディレクトリに依存しない）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("State")]
    public sealed class ConfirmDecisionCentralizationTests
    {
        /// <summary>Applier 以外から呼んではいけない状態機械のメソッド。</summary>
        private static readonly string[] GuardedMethods =
        {
            "ResolveConfirm",
            "CancelConfirm",
            "ApproveResetOrigin",
            "ApproveRestoreAutosave",
            "DeclineRestoreAutosave"
        };

        /// <summary>呼んでよいファイル（Applier 本体と状態機械の定義）。</summary>
        private static readonly string[] AllowedFiles =
        {
            "ConfirmDecisionApplier.cs",
            "AppStateMachine.cs"
        };

        /// <summary>
        /// <b><c>Runtime/</c> に Applier 以外の直接呼びが無いこと。</b>
        /// </summary>
        [Test]
        public void Runtime_OnlyTheApplierCallsTheStateMachineConfirmMethods()
        {
            string runtimeRoot = Path.Combine(Application.dataPath, "Mrocks", "Runtime");
            Assert.IsTrue(Directory.Exists(runtimeRoot), $"Runtime が見つかりません: {runtimeRoot}");

            var offenders = new List<string>();

            foreach (string file in Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(file);
                if (IsAllowed(fileName)) continue;

                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];

                    // コメント行は除く（説明のためにメソッド名を書くのは自由）。
                    string trimmed = line.TrimStart();
                    if (trimmed.StartsWith("//") || trimmed.StartsWith("///") ||
                        trimmed.StartsWith("*") || trimmed.StartsWith("/*"))
                    {
                        continue;
                    }

                    foreach (string method in GuardedMethods)
                    {
                        // `xxx.CancelConfirm(` の形だけを拾う（宣言・ドキュメント参照は除く）。
                        if (!Regex.IsMatch(line, @"\." + method + @"\s*\(")) continue;

                        offenders.Add($"{fileName}:{i + 1}: {trimmed}");
                    }
                }
            }

            Assert.IsEmpty(offenders,
                "状態機械の操作は ConfirmDecisionApplier に一本化してください（レビュー指摘 FIX-C）。" +
                "直接呼びが見つかりました:\n" + string.Join("\n", offenders));
        }

        /// <summary>
        /// <b>キャンセルも Applier 経由で閉じること。</b><see cref="ConfirmButton.Cancel"/> の
        /// 決定が <see cref="ConfirmDecisionKind.Cancel"/> で、状態機械が閉じる。
        /// </summary>
        [Test]
        public void CancelGoesThroughTheApplier_AndClosesTheDialog()
        {
            var machine = new AppStateMachine();
            machine.NotifyInitialized(true);
            machine.RequestNewWorld();
            machine.RequestResetOrigin();

            Assert.IsTrue(machine.IsConfirming, "前提: 確認が開いている");

            ConfirmDecisionKind kind =
                ConfirmDecisionApplier.Apply(machine, ConfirmReason.ResetOrigin, ConfirmButton.Cancel);

            Assert.AreEqual(ConfirmDecisionKind.Cancel, kind);
            Assert.IsFalse(machine.IsConfirming, "キャンセルでダイアログが閉じる");
            Assert.AreEqual(AppState.WorldEditing, machine.State, "背面の状態は変わらない");
        }

        private static bool IsAllowed(string fileName)
        {
            for (int i = 0; i < AllowedFiles.Length; i++)
            {
                if (AllowedFiles[i] == fileName) return true;
            }

            return false;
        }
    }
}
