using HalconDotNet;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
namespace SmartVisionStation
{
    public partial class MainWindow : Window
    {
        private HObject _currentImage;
        // 是否正在框选 ROI
        private bool _isDrawingROI = false;

        // ROI 起点坐标
        private System.Windows.Point _roiStartPoint;

        // 当前正在绘制的矩形框
        private Rectangle? _roiRectangle;

        // 当前图片的尺寸
        private double _imageWidth;
        private double _imageHeight;

        // HALCON 当前显示区域
        private double _partRow1;
        private double _partCol1;
        private double _partRow2;
        private double _partCol2;

        public MainWindow()
        {
            InitializeComponent();
        }

        // 鼠标按下事件
        private void HalconWindow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_isDrawingROI)
                return;

            _roiStartPoint = e.GetPosition(HalconWindow);

            e.Handled = true;

            HalconWindow.CaptureMouse();
        }


        // 鼠标移动事件
        private void HalconWindow_MouseMove( object sender, MouseEventArgs e)
        {
            // 当前没有进行 ROI 框选，直接返回
            if (!_isDrawingROI)
                return;
            e.Handled = true;
            // 鼠标左键没有按住，不执行绘制
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            // 获取当前鼠标位置
            System.Windows.Point currentPoint =
                e.GetPosition(ROICanvas);

            // 计算矩形左上角坐标
            double left = Math.Min(
                _roiStartPoint.X,
                currentPoint.X
            );

            double top = Math.Min(
                _roiStartPoint.Y,
                currentPoint.Y
            );

            // 计算矩形宽度和高度
            double width = Math.Abs(
                currentPoint.X - _roiStartPoint.X
            );

            double height = Math.Abs(
                currentPoint.Y - _roiStartPoint.Y
            );

            // 第一次绘制时创建矩形
            if (_roiRectangle == null)
            {
                _roiRectangle = new Rectangle();

                _roiRectangle.Stroke = Brushes.LimeGreen;
                _roiRectangle.StrokeThickness = 2;
                _roiRectangle.Fill = Brushes.Transparent;

                ROICanvas.Children.Add(_roiRectangle);
            }

            // 更新矩形位置和大小
            Canvas.SetLeft(_roiRectangle, left);
            Canvas.SetTop(_roiRectangle, top);

            _roiRectangle.Width = width;
            _roiRectangle.Height = height;
        }

        // 鼠标松开事件
        private void HalconWindow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // 如果当前没有进行 ROI 框选，直接返回
            if (!_isDrawingROI)
                return;

            e.Handled = true;

            // 结束 ROI 框选
            _isDrawingROI = false;

            // 释放鼠标捕获
            HalconWindow.ReleaseMouseCapture();

            // 检查矩形是否有效
            if (_roiRectangle == null ||
                _roiRectangle.Width < 5 ||
                _roiRectangle.Height < 5)
            {
                if (_roiRectangle != null)
                {
                    ROICanvas.Children.Remove(_roiRectangle);
                    _roiRectangle = null;
                }

                MessageBox.Show("ROI 区域太小，请重新框选！");
                return;
            }

            // 展示框选矩形坐标
            double roiLeft = Canvas.GetLeft(_roiRectangle);
            double roiTop = Canvas.GetTop(_roiRectangle);

            double roiWidth = _roiRectangle.Width;
            double roiHeight = _roiRectangle.Height;

            MessageBox.Show(
                $"ROI 界面坐标：\n" +
                $"左边：{roiLeft:F1}\n" +
                $"上边：{roiTop:F1}\n" +
                $"宽度：{roiWidth:F1}\n" +
                $"高度：{roiHeight:F1}");


            ConvertRoiToHalcon(
    out double row1,
    out double column1,
    out double row2,
    out double column2
);

            MessageBox.Show(
                $"HALCON 图像坐标：\n\n" +
                $"Row1：{row1:F2}\n" +
                $"Column1：{column1:F2}\n" +
                $"Row2：{row2:F2}\n" +
                $"Column2：{column2:F2}"
            );

            MessageBox.Show("ROI 框选完成！");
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

                // 6. 根据窗口和图片的宽高比例设置显示区域
                double imageWidth = width.D;
                double imageHeight = height.D;

                _imageWidth = imageWidth;
                _imageHeight = imageHeight;

                double controlWidth = HalconWindow.ActualWidth;
                double controlHeight = HalconWindow.ActualHeight;

                double imageAspect = imageWidth / imageHeight;
                double controlAspect = controlWidth / controlHeight;

                double row1 = 0;
                double col1 = 0;
                double row2 = imageHeight - 1;
                double col2 = imageWidth - 1;

                // 窗口比图片更宽：扩展左右显示范围
                if (controlAspect > imageAspect)
                {
                    double targetWidth = imageHeight * controlAspect;
                    double extraWidth = (targetWidth - imageWidth) / 2;

                    col1 = -extraWidth;
                    col2 = imageWidth - 1 + extraWidth;
                }
                // 窗口比图片更高：扩展上下显示范围
                else
                {
                    double targetHeight = imageWidth / controlAspect;
                    double extraHeight = (targetHeight - imageHeight) / 2;

                    row1 = -extraHeight;
                    row2 = imageHeight - 1 + extraHeight;
                }

                // 保存当前显示范围，供 ROI 坐标转换使用
                _partRow1 = row1;
                _partCol1 = col1;
                _partRow2 = row2;
                _partCol2 = col2;

                HalconWindow.HalconWindow.SetPart(
                    row1, col1, row2, col2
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


        private void ConvertRoiToHalcon(
    out double row1,
    out double column1,
    out double row2,
    out double column2)
        {
            // 获取 WPF 画布尺寸
            double canvasWidth = ROICanvas.ActualWidth;
            double canvasHeight = ROICanvas.ActualHeight;

            // 获取 WPF 矩形位置和大小
            double x1 = Canvas.GetLeft(_roiRectangle);
            double y1 = Canvas.GetTop(_roiRectangle);

            double x2 = x1 + _roiRectangle.Width;
            double y2 = y1 + _roiRectangle.Height;

            // WPF 坐标转换成 HALCON 图像坐标
            column1 = _partCol1 +
                x1 / canvasWidth * (_partCol2 - _partCol1 + 1);

            column2 = _partCol1 +
                x2 / canvasWidth * (_partCol2 - _partCol1 + 1);

            row1 = _partRow1 +
                y1 / canvasHeight * (_partRow2 - _partRow1 + 1);

            row2 = _partRow1 +
                y2 / canvasHeight * (_partRow2 - _partRow1 + 1);

            // 限制在原始图像范围内
            row1 = Math.Max(0, Math.Min(row1, _imageHeight - 1));
            row2 = Math.Max(0, Math.Min(row2, _imageHeight - 1));

            column1 = Math.Max(0, Math.Min(column1, _imageWidth - 1));
            column2 = Math.Max(0, Math.Min(column2, _imageWidth - 1));
        }



        private void CreateModel_Click(object sender, RoutedEventArgs e)
        {
            if (_currentImage == null)
            {
                MessageBox.Show("请先打开一张图片！");
                return;
            }

            _isDrawingROI = true;

            MessageBox.Show("请在图像上按住鼠标左键，拖动框选模板区域。");
        }
    }
}