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

        // 保存当前裁剪出来的 ROI 图像
        private HObject? _croppedImage;
        private HObject? _templateImage;
        private HTuple _acqHandle = new HTuple();
        private bool _cameraConnected;

        // HALCON 形状模板句柄
        private HTuple _modelID = new HTuple();

        // 标记是否已经创建模板
        private bool _modelCreated = false;
        private HObject? _currentImage;
        // 是否正在框选 ROI
        private bool _isDrawingROI = false;

        // 是否锁定图像显示区域，锁定后禁止鼠标平移和缩放
        private bool _isImageLocked = true;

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

        // 保存模板轮廓
        private HObject? _modelContours;

        public MainWindow()
        {
            InitializeComponent();
        }

        // 鼠标按下事件
        private void HalconWindow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isImageLocked && !_isDrawingROI)
            {
                e.Handled = true;
                return;
            }

            if (!_isDrawingROI)
                return;

            _roiStartPoint = e.GetPosition(TemplateHalconWindow);

            e.Handled = true;

            TemplateHalconWindow.CaptureMouse();
        }


        // 鼠标移动事件
        private void HalconWindow_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isImageLocked && !_isDrawingROI)
            {
                e.Handled = true;
                return;
            }

            // 当前没有进行 ROI 框选，直接返回
            if (!_isDrawingROI)
                return;
            e.Handled = true;
            // 鼠标左键没有按住，不执行绘制
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            // 获取当前鼠标位置
            System.Windows.Point currentPoint =
                e.GetPosition(TemplateROICanvas);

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

                TemplateROICanvas.Children.Add(_roiRectangle);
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
            if (_isImageLocked && !_isDrawingROI)
            {
                e.Handled = true;
                return;
            }

            // 如果当前没有进行 ROI 框选，直接返回
            if (!_isDrawingROI)
                return;

            e.Handled = true;

            // 结束 ROI 框选
            _isDrawingROI = false;

            // 释放鼠标捕获
            TemplateHalconWindow.ReleaseMouseCapture();

            // 检查矩形是否有效
            if (_roiRectangle == null ||
                _roiRectangle.Width < 5 ||
                _roiRectangle.Height < 5)
            {
                if (_roiRectangle != null)
                {
                    TemplateROICanvas.Children.Remove(_roiRectangle);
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

            // 1. 根据坐标生成矩形区域
            HOperatorSet.GenRectangle1(
                out HObject roiRegion,
                row1,
                column1,
                row2,
                column2
            );

            // 2. 限制图像处理区域
            HOperatorSet.ReduceDomain(
                _templateImage,
                roiRegion,
                out HObject reducedImage
            );

            // 3. 真正裁剪出 ROI 图像
            // 释放之前的 ROI 图像
            _croppedImage?.Dispose();

            // 保存新的 ROI 图像
            HOperatorSet.CropDomain(
                reducedImage,
                out _croppedImage
            );

            // 移除界面上的 ROI 框，只保留裁剪后的图像
            if (_roiRectangle != null)
            {
                TemplateROICanvas.Children.Remove(_roiRectangle);
                _roiRectangle = null;
            }

            // 将显示区域调整为裁剪图像的完整范围
            SetDisplayPartForImage(_croppedImage, true);

            // 4. 清空窗口并显示裁剪结果
            TemplateHalconWindow.HalconWindow.ClearWindow();
            TemplateHalconWindow.HalconWindow.DispObj(_croppedImage);
            // ROI 裁剪完成，自动创建 Shape Model
            CreateShapeModel();

            MessageBox.Show(
                $"HALCON 图像坐标：\n\n" +
                $"Row1：{row1:F2}\n" +
                $"Column1：{column1:F2}\n" +
                $"Row2：{row2:F2}\n" +
                $"Column2：{column2:F2}"
            );

            MessageBox.Show("ROI 框选完成！");
        }

        private void HalconWindow_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_isImageLocked)
                e.Handled = true;
        }

        private void HalconWindow_MouseButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isImageLocked &&
                !(e.ChangedButton == MouseButton.Left && _isDrawingROI))
                e.Handled = true;
        }

        private void HalconWindow_MouseButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isImageLocked &&
                !(e.ChangedButton == MouseButton.Left && _isDrawingROI))
                e.Handled = true;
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

        private void ConnectCamera_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_cameraConnected)
                {
                    HOperatorSet.CloseFramegrabber(_acqHandle);
                    _acqHandle.Dispose();
                    _acqHandle = new HTuple();
                    _cameraConnected = false;
                }

                HOperatorSet.OpenFramegrabber(
                    "MediaFoundation",
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    "progressive",
                    -1,
                    "default",
                    -1,
                    "false",
                    "default",
                    "default",
                    0,
                    -1,
                    out _acqHandle
                );

                _cameraConnected = true;
                CameraStatusText.Text = "状态：相机已连接";
                MessageBox.Show("相机连接成功！");
            }
            catch (HalconException ex)
            {
                _cameraConnected = false;
                CameraStatusText.Text = "状态：连接失败";
                MessageBox.Show("相机连接失败：\n" + ex.Message);
            }
        }

        private void GrabCameraImage_Click(object sender, RoutedEventArgs e)
        {
            if (!_cameraConnected)
            {
                MessageBox.Show("请先连接相机。");
                return;
            }

            try
            {
                HOperatorSet.GrabImageAsync(
                    out HObject cameraImage,
                    _acqHandle,
                    -1
                );

                _currentImage?.Dispose();
                _currentImage = cameraImage;
                MatchResultText.Text = string.Empty;
                MatchResultPanel.Visibility = Visibility.Collapsed;

                MatchHalconWindow.HalconWindow.ClearWindow();
                SetDisplayPartForImage(cameraImage, false);
                MatchHalconWindow.HalconWindow.DispObj(cameraImage);
                CameraStatusText.Text = "状态：已连接，已采集一帧";
            }
            catch (HalconException ex)
            {
                CameraStatusText.Text = "状态：采集失败";
                MessageBox.Show("采集图像失败：\n" + ex.Message);
            }
        }

        // 创建匹配模板
        private void CreateShapeModel()
        {
            // 1. 检查 ROI 图像是否存在
            if (_croppedImage == null)
            {
                MessageBox.Show("请先绘制 ROI！");
                return;
            }

            try
            {
                // 2. 创建形状模板
                HOperatorSet.CreateShapeModel(
                                _croppedImage,
                                "auto",
                                -Math.PI,
                                Math.PI * 2,
                                "auto",
                                "auto",
                                "use_polarity",
                                "auto",
                                "auto",
                                out _modelID
                            );

                // 获取模板轮廓
                HOperatorSet.GetShapeModelContours(
                    out _modelContours,
                    _modelID,
                    1
                );

                // 清空窗口
                TemplateHalconWindow.HalconWindow.ClearWindow();

                // 显示裁剪后的 ROI 图像和模板轮廓
                TemplateHalconWindow.HalconWindow.DispObj(_croppedImage);
                TemplateHalconWindow.HalconWindow.SetColor("green");

                HOperatorSet.GetImageSize(
                    _croppedImage,
                    out HTuple templateWidth,
                    out HTuple templateHeight
                );

                HOperatorSet.VectorAngleToRigid(
                    0,
                    0,
                    0,
                    templateHeight.D / 2.0,
                    templateWidth.D / 2.0,
                    0,
                    out HTuple templateTransform
                );

                HOperatorSet.AffineTransContourXld(
                    _modelContours,
                    out HObject alignedContours,
                    templateTransform
                );

                try
                {
                    TemplateHalconWindow.HalconWindow.DispObj(alignedContours);
                }
                finally
                {
                    alignedContours.Dispose();
                    templateTransform.Dispose();
                    templateWidth.Dispose();
                    templateHeight.Dispose();
                }

                // 3. 标记模板创建成功
                _modelCreated = true;

                MessageBox.Show("Shape Model 模板创建成功！");
            }
            catch (HalconException ex)
            {
                MessageBox.Show(
                    "模板创建失败：\n" + ex.Message
                );
            }
        }

        private void OpenTemplateImage_Click(object sender, RoutedEventArgs e)
        {
            LoadImage(true);
        }

        private void OpenMatchImage_Click(object sender, RoutedEventArgs e)
        {
            LoadImage(false);
        }

        private void LoadImage(bool isTemplateImage)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = isTemplateImage ? "选择模板图片" : "选择待匹配图片",
                Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff"
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                HOperatorSet.ReadImage(out HObject newImage, dialog.FileName);

                if (isTemplateImage)
                {
                    _templateImage?.Dispose();
                    _templateImage = newImage;
                    _croppedImage?.Dispose();
                    _croppedImage = null;
                    _modelContours?.Dispose();
                    _modelContours = null;
                    _modelID.Dispose();
                    _modelID = new HTuple();
                    _modelCreated = false;
                }
                else
                {
                    _currentImage?.Dispose();
                    _currentImage = newImage;
                }

                if (!isTemplateImage)
                {
                    MatchResultText.Text = string.Empty;
                    MatchResultPanel.Visibility = Visibility.Collapsed;
                }

                if (isTemplateImage)
                {
                    TemplateHalconWindow.HalconWindow.ClearWindow();
                    SetDisplayPartForImage(newImage, true);
                    TemplateHalconWindow.HalconWindow.DispObj(newImage);
                }
                else
                {
                    MatchHalconWindow.HalconWindow.ClearWindow();
                    SetDisplayPartForImage(newImage, false);
                    MatchHalconWindow.HalconWindow.DispObj(newImage);
                }

                MessageBox.Show(
                    isTemplateImage ? "模板图片加载成功！" : "待匹配图片加载成功！");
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
            double canvasWidth = TemplateROICanvas.ActualWidth;
            double canvasHeight = TemplateROICanvas.ActualHeight;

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

        private void SetDisplayPartForImage(HObject image, bool isTemplateImage)
        {
            HOperatorSet.GetImageSize(
                image,
                out HTuple width,
                out HTuple height
            );

            try
            {
                double imageWidth = width.D;
                double imageHeight = height.D;
                FrameworkElement displayControl = isTemplateImage
                    ? TemplateHalconWindow
                    : MatchHalconWindow;
                double controlWidth = displayControl.ActualWidth;
                double controlHeight = displayControl.ActualHeight;

                _imageWidth = imageWidth;
                _imageHeight = imageHeight;

                if (imageWidth <= 0 || imageHeight <= 0 ||
                    controlWidth <= 0 || controlHeight <= 0)
                {
                    return;
                }

                double imageAspect = imageWidth / imageHeight;
                double controlAspect = controlWidth / controlHeight;

                double row1 = 0;
                double column1 = 0;
                double row2 = imageHeight - 1;
                double column2 = imageWidth - 1;

                if (controlAspect > imageAspect)
                {
                    double targetWidth = imageHeight * controlAspect;
                    double extraWidth = (targetWidth - imageWidth) / 2;
                    column1 = -extraWidth;
                    column2 = imageWidth - 1 + extraWidth;
                }
                else
                {
                    double targetHeight = imageWidth / controlAspect;
                    double extraHeight = (targetHeight - imageHeight) / 2;
                    row1 = -extraHeight;
                    row2 = imageHeight - 1 + extraHeight;
                }

                _partRow1 = row1;
                _partCol1 = column1;
                _partRow2 = row2;
                _partCol2 = column2;

                if (isTemplateImage)
                {
                    TemplateHalconWindow.HalconWindow.SetPart(
                        row1, column1, row2, column2);
                }
                else
                {
                    MatchHalconWindow.HalconWindow.SetPart(
                        row1, column1, row2, column2);
                }
            }
            finally
            {
                width.Dispose();
                height.Dispose();
            }
        }



        private void CreateModel_Click(object sender, RoutedEventArgs e)
        {
            if (_templateImage == null)
            {
                MessageBox.Show("请先打开模板图片！");
                return;
            }
            // 进入 ROI 绘制状态
            _isDrawingROI = true;

            MessageBox.Show("请在图像上按住鼠标左键，拖动框选模板区域。");
        }

        private void FindModel_Click(object sender, RoutedEventArgs e)
        {
            if (!_modelCreated)
            {
                MessageBox.Show("请先创建 Shape Model 模板！");
                return;
            }

            if (_currentImage == null)
            {
                MessageBox.Show("请先打开待匹配图片！");
                return;
            }

            // 调用真正的模板匹配函数
            FindShapeModel();
        }


        private void FindShapeModel()
        {
            // 初始化 HALCON 输出变量
            HTuple row = new HTuple();
            HTuple column = new HTuple();
            HTuple angle = new HTuple();
            HTuple score = new HTuple();

            HObject contours = new HObject();

            try
            {
                MatchResultText.Text = string.Empty;
                MatchResultPanel.Visibility = Visibility.Collapsed;

                // 匹配时恢复原始图像的完整显示范围
                SetDisplayPartForImage(_currentImage, false);

                // 1. 清空 HALCON 窗口
                MatchHalconWindow.HalconWindow.ClearWindow();

                // 2. 显示当前图像
                MatchHalconWindow.HalconWindow.DispObj(_currentImage);

                // 3. 执行 Shape Model 匹配
                HOperatorSet.FindShapeModel(
                    _currentImage,
                    _modelID,
                    -Math.PI,
                    Math.PI * 2,
                    0.4,
                    10,
                    0.5,
                    "least_squares",
                    0,
                    0.8,
                    out row,
                    out column,
                    out angle,
                    out score
                );

                // 4. 判断是否找到目标
                if (score.Length == 0)
                {
                    MatchResultText.Text = "没有找到匹配目标！";
                    MatchResultPanel.Visibility = Visibility.Visible;
                    return;
                }

                // 5. 获取模板轮廓
                HOperatorSet.GetShapeModelContours(
                    out contours,
                    _modelID,
                    1
                );

                MatchHalconWindow.HalconWindow.SetColor("green");

                // 6. 遍历所有匹配结果
                string resultText = $"成功找到 {score.Length} 个目标！\n\n";

                for (int i = 0; i < score.Length; i++)
                {
                    HTuple homMat2D = new HTuple();
                    HObject transformedContours = new HObject();

                    try
                    {
                        // 计算当前目标的刚性变换矩阵
                        HOperatorSet.VectorAngleToRigid(
                            0,
                            0,
                            0,
                            row[i],
                            column[i],
                            angle[i],
                            out homMat2D
                        );

                        // 将模板轮廓变换到目标位置
                        HOperatorSet.AffineTransContourXld(
                            contours,
                            out transformedContours,
                            homMat2D
                        );

                        // 显示当前目标轮廓
                        MatchHalconWindow.HalconWindow.DispObj(
                            transformedContours
                        );

                        // 记录匹配信息
                        // 将 HALCON HTuple 转换为 C# double
                        double rowValue = row[i].D;
                        double columnValue = column[i].D;
                        double angleValue = angle[i].D;
                        double scoreValue = score[i].D;

                        // 将弧度转换为角度
                        double angleDegree = angleValue * 180.0 / Math.PI;

                        // 记录匹配信息
                        resultText +=
                            $"目标 {i + 1}\n" +
                            $"Row：{rowValue:F2}\n" +
                            $"Column：{columnValue:F2}\n" +
                            $"Angle：{angleDegree:F2}°\n" +
                            $"Score：{scoreValue:F3}\n\n";
                    }
                    finally
                    {
                        // 释放当前目标的临时资源
                        transformedContours.Dispose();
                        homMat2D.Dispose();
                    }
                }

                // 7. 在匹配图片上显示所有匹配结果
                MatchResultText.Text = resultText;
                MatchResultPanel.Visibility = Visibility.Visible;
            }
            catch (HalconException ex)
            {
                MessageBox.Show("模板匹配失败：\n" + ex.Message);
            }
            finally
            {
                // 8. 统一释放资源
                contours.Dispose();

                row.Dispose();
                column.Dispose();
                angle.Dispose();
                score.Dispose();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_cameraConnected)
            {
                HOperatorSet.CloseFramegrabber(_acqHandle);
                _cameraConnected = false;
            }

            _acqHandle.Dispose();
            _currentImage?.Dispose();
            _templateImage?.Dispose();
            _croppedImage?.Dispose();
            _modelContours?.Dispose();
            _modelID.Dispose();

            base.OnClosed(e);
        }
    }
}