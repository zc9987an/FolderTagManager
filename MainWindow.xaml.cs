using Microsoft.WindowsAPICodePack.Dialogs;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace FolderTagManager
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    
    public partial class MainWindow : Window
    {
        public MainWindow()                                                    //主窗口
        {
            InitializeComponent();
            lstFolders.ItemsSource = FolderItems;
            tagPanel.ItemsSource = Tags;
        }

        private ObservableCollection<FolderItem> FolderItems 
            =new ObservableCollection<FolderItem>();

        private void Button_Click(object sender, RoutedEventArgs e)                         //浏览按钮
        {
            var path = FolderPickerService.PickFolder();
            //MessageBox.Show(path);                                                           //验证用
            if (path == null) return;

            txtPath.Text = path;
            //MessageBox.Show(txtPath.Text);                                                   //验证用

            LoadFolders(path);
        }

        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {

        }

        private void close_Click(object sender, RoutedEventArgs e)
        {
             Close();
        }                           //关闭按钮

        private void LoadFolders(string path)                                                   //加载/刷新文件夹框
        { 
            FolderItems.Clear();
            string[] folders = Directory.GetDirectories(path);

            foreach(var folder in folders)
            {
                var item = new FolderItem
                {
                    Name = System.IO.Path.GetFileName(folder),
                    IsChecked = false
                };

                item.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == "IsChecked")
                        NotifyChange();
                };

                FolderItems.Add(item);
            }    
        }

        private ObservableCollection<string> Tags = new ObservableCollection<string>();

        private void Input_KeyDown(object sender, KeyEventArgs e)                                       //回车键事件
        {
            if (e.Key != Key.Enter)
                return;

            if (sender == txtTag)
            {
                AddTag();
            }
            else if (sender == txtPath)
            {
                var path = txtPath.Text.Trim();

                if (string.IsNullOrWhiteSpace(path))
                {
                    MessageBox.Show("请输入路径");
                    return;
                }

                if (!Directory.Exists(path))
                {
                    MessageBox.Show("路径不存在");
                    return;
                }

                LoadFolders(path);
            }
        }

        private void AddTag_Click(object sender, RoutedEventArgs e)                             //tag增加按钮
        {
            AddTag();
        }
        private void Tag_Click(object sender, RoutedEventArgs e)
        {
            string tag = (string)((Button)sender).Content;

            var result = MessageBox.Show(
                $"确定删除标签：{tag}？",
                "确认删除",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                Tags.Remove(tag);
                NotifyChange();
            }
        }
        
        private void AddTag()                                                               //tag增加事件
        {
            string tag = txtTag.Text?.Trim();

            //防止空值
            if (string.IsNullOrWhiteSpace(tag))
            {
                ShowToast("标签不能为空");
                return;
            }
            //防止重复tag
            if (Tags.Contains(tag))
            {
                ShowToast("标签已存在");
                return;
            }

            Tags.Add(tag);

            NotifyChange();

            txtTag.Clear();

            txtTag.Focus();
        }
        private void ShowToast(string message)
        {
            toastText.Text = message;
            toast.IsOpen = true;

            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };

            timer.Tick += (s, e) =>
            {
                toast.IsOpen = false;
                timer.Stop();
            };

            timer.Start();
        }

        private void Execute_Click(object sender, RoutedEventArgs e)                        //运行按钮
        {
            var selectedFolders = FolderItems.Where(x => x.IsChecked).ToList();
            int success = 0;
            int fail = 0;

            if (selectedFolders.Count == 0)
            {
                ShowToast("没有选中任何文件夹");
                return;
            }

            string path = txtPath.Text.Trim();


            var result = MessageBox.Show(
           "确定要执行批量重命名吗？",
            "确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;

            WriteLog("========== EXECUTE START ==========");
            var results = RunRename(false);

            lastUndoList.Clear();                               //撤销清单清空录入

            foreach (var item in results.Where(x => x.Success))
            {
                lastUndoList.Add(
                    (item.NewPath, item.OldPath)
                );
            }


            success = results.Count(x => x.Success);
            fail = results.Count(x => !x.Success);

            ShowToast($"完成：成功{success} 失败{fail}");

            WriteLog(
                $"EXECUTE END | Success:{success} Fail:{fail}");

            LoadFolders(GetCurrentPath());    // 刷新列表

            NotifyChange();
        }

        private void RefreshPreview()                                                       //刷新预览窗口
        {
            var results = RunRename(true);

            txtPreview.Text = string.Join(
                Environment.NewLine,
                results.Select(x =>
                    $"{Path.GetFileName(x.NewPath)}"));
        }

        private void NotifyChange()                                                 //状态更新
        {
            RefreshPreview();
        }

        private string BuildTagText()                                               //建立标签文本事件
        {
            string tagText = "";

            foreach (var tag in Tags)
            {
                tagText += $"{tag}";
            }

            return tagText;
        }
        private string BuildNewName(string folderName)
        {
            return $"{BuildTagText()}{folderName}";
        }

        public class RenameResult                                               //定义操作结果模型
        {
            public string OldPath { get; set; }
            public string NewPath { get; set; }
            public string Name { get; set; }
            public bool Success { get; set; }
            public string Error { get; set; }
        }

        private List<RenameResult> RunRename(bool isDryRun)                               //重命名引擎
        {
            var results = new List<RenameResult>();

            string path = txtPath.Text.Trim();

            foreach (var item in FolderItems)
            {
                if (!item.IsChecked)
                    continue;

                string oldPath = Path.Combine(path, item.Name);
                string newName = BuildNewName(item.Name);
                string newPath = Path.Combine(path, newName);

                var result = new RenameResult
                {
                    OldPath = oldPath,
                    NewPath = newPath,
                    Name = item.Name
                };

                // 冲突检查（统一逻辑）
                if (Directory.Exists(newPath))
                {
                    result.Success = false;
                    result.Error = "已存在";
                    results.Add(result);
                    continue;
                }

                try
                {
                    if (!isDryRun)
                    {
                        Directory.Move(oldPath, newPath);
                        WriteLog(
                            $"SUCCESS | {oldPath} -> {newPath}");
                    }

                    result.Success = true;
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.Error = ex.Message;

                    WriteLog(
                        $"FAIL | {oldPath} -> {newPath} | {ex.Message}");
                }

                results.Add(result);
            }

            return results;
        }

        //创建撤销清单实体
        private List<(string NewPath, string OldPath)> lastUndoList
            = new();
        //去除空格封装
        private string GetCurrentPath()
        {
            return txtPath.Text.Trim();
        }

        //撤销按钮
        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (lastUndoList.Count == 0)
            {
                ShowToast("没有可撤销操作");
                return;
            }

            var confirm = MessageBox.Show(
            "确定撤销上一次重命名？",
            "确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;

            int success = 0;
            int fail = 0;

            foreach (var item in lastUndoList)
            {
                try
                {
                    Directory.Move(
                        item.NewPath,
                        item.OldPath);

                    WriteLog(
                        $"UNDO | {item.NewPath} -> {item.OldPath}");
                    success++;
                }
                catch
                {
                    fail++;
                }
            }

            ShowToast($"撤销完成 成功{success} 失败{fail}");

            lastUndoList.Clear();

            LoadFolders(GetCurrentPath());

            NotifyChange();
        }
        private void WriteLog(string message)
        {
            string logPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "log.txt");

            File.AppendAllText(
                logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
        }


        private void txtTag_TextChanged(object sender, TextChangedEventArgs e)
        {

        }

        private void txtPreview_TextChanged(object sender, TextChangedEventArgs e)
        {

        }
    }
}