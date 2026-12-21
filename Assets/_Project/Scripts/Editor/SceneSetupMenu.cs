using System.IO;
using System.Linq;
using Mine3D.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mine3D.Editor
{
    /// <summary>
    /// メニュー「Mine3D」から、ゲーム用のシーンを自動で作る。
    /// シーンファイルを手作業で組み立てずに済むようにするための補助。
    /// </summary>
    public static class SceneSetupMenu
    {
        private const string SceneDirectory = "Assets/_Project/Scenes";
        private const string ScenePath = SceneDirectory + "/Minesweeper2D.unity";

        [MenuItem("Mine3D/Create Minesweeper 2D Scene")]
        public static void CreateMinesweeper2DScene()
        {
            if (File.Exists(ScenePath))
            {
                bool overwrite = EditorUtility.DisplayDialog(
                    "Minesweeper2D シーン",
                    $"{ScenePath} は既にあります。作り直しますか？\n（「開く」を選ぶと既存のシーンを開きます）",
                    "作り直す",
                    "開く");
                if (!overwrite)
                {
                    OpenScene();
                    return;
                }
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(SceneDirectory);

            // カメラとライトだけの新規シーンに、ゲーム本体のオブジェクトを 1 つ置く
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var game = new GameObject("MinesweeperGame");
            game.AddComponent<MinesweeperGame>();
            Selection.activeGameObject = game;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            AddToBuildSettingsFirst(ScenePath);

            Debug.Log($"[Mine3D] {ScenePath} を作成しました。Play ボタンで遊べます。");
        }

        [MenuItem("Mine3D/Open Minesweeper 2D Scene")]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog("Minesweeper2D シーン", "シーンがまだありません。先に「Create Minesweeper 2D Scene」を実行してください。", "OK");
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath);
            }
        }

        private static void AddToBuildSettingsFirst(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
