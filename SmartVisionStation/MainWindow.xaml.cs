using System.Windows;
using HalconDotNet;
using Microsoft.Win32;
namespace SmartVisionStation
{
    public partial class MainWindow : Window
    {
        private HObject _currentImage;

        public MainWindow()
        {
            InitializeComponent();
        }

        private void TestHalcon_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                HOperatorSet.GetSystem("version", out HTuple version);

                MessageBox.Show(
                    "HALCON 运行成功！\n版本：" + version.ToString()
                );

                version.Dispose();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "HALCON 调用失败：\n" + ex.Message
                );
            }
        }

        private void OpenImage_Click(object sender, RoutedEventArgs e)
        {
            // 1. 创建文件选择对话框
            OpenFileDialog dialog = new OpenFileDialog();

            dialog.Title = "选择图片";
            dialog.Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff";

            // 2. 用户选择图片后继续执行
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                // 3. 使用 HALCON 读取图片
                HOperatorSet.ReadImage(out HObject newImage, dialog.FileName);

                // 4. 获取图片宽度和高度
                HOperatorSet.GetImageSize(
                    newImage,
                    out HTuple width,
                    out HTuple height
                );

                // 5. 清空原来的显示内容
                HalconWindow.HalconWindow.ClearWindow();

                // 6. 设置显示区域，使整张图片能够显示
                HalconWindow.HalconWindow.SetPart(
                    0, 0, height.I - 1, width.I - 1
                );

                // 7. 显示图片
                HalconWindow.HalconWindow.DispObj(newImage);

                // 8. 释放上一张图片
                if (_currentImage != null)
                {
                    _currentImage.Dispose();
                }

                // 9. 保存当前图片对象
                _currentImage = newImage;

                // 10. 释放临时参数
                width.Dispose();
                height.Dispose();

                MessageBox.Show("图片加载成功！");
            }
            catch (Exception ex)
            {
                MessageBox.Show("图片加载失败：\n" + ex.Message);
            }
        }


    }
}