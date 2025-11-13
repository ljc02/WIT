# BWT901BLE5.0 UWP 蓝牙快速开始指南

## 简介

本指南将帮助你快速使用 **Windows UWP API** 连接和控制 BWT901BLE5.0 IMU 传感器。

## 前置要求

- Windows 10 1809 (Build 17763) 或更高版本
- Visual Studio 2019 或更高版本
- UWP 开发工具包

## 快速开始（5 分钟）

### 第 1 步：配置项目权限

在你的 UWP 项目的 `Package.appxmanifest` 文件中添加蓝牙权限：

```xml
<Capabilities>
  <DeviceCapability Name="bluetooth" />
</Capabilities>
```

### 第 2 步：复制示例代码

将 `UWP_Example_SimpleBWT901BLE.cs` 文件复制到你的项目中。

### 第 3 步：使用示例

```csharp
using SimpleBWT901BLE;

public class MainPage
{
    private BWT901BLEExample example;

    public MainPage()
    {
        example = new BWT901BLEExample();
        example.Initialize();
    }

    // 当页面关闭时
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        example.Cleanup();
        base.OnNavigatedFrom(e);
    }
}
```

### 第 4 步：运行程序

运行程序后，它将自动：

1. 扫描附近的蓝牙设备
2. 连接到名称包含 "WT" 的设备
3. 开始接收和解析传感器数据
4. 在调试窗口打印数据

## 核心功能说明

### 1. 扫描设备

```csharp
var scanner = new BWT901BLEScanner();
scanner.OnDeviceFound += (mac, name, device) =>
{
    Debug.WriteLine($"发现设备: {name} ({mac})");
};
scanner.StartScan();
```

### 2. 连接设备

```csharp
var client = new BWT901BLEClient();
client.OnConnectionStatusChanged += (isConnected) =>
{
    Debug.WriteLine($"连接状态: {isConnected}");
};

bool connected = await client.ConnectAsync(device);
```

### 3. 接收数据

```csharp
var parser = new BWT901BLEProtocolParser();
parser.OnSensorDataParsed += (data) =>
{
    Debug.WriteLine($"加速度: ({data.AccX}, {data.AccY}, {data.AccZ})g");
    Debug.WriteLine($"角速度: ({data.GyroX}, {data.GyroY}, {data.GyroZ})°/s");
    Debug.WriteLine($"角度: ({data.AngleX}, {data.AngleY}, {data.AngleZ})°");
};

client.OnDataReceived += (data) =>
{
    parser.ProcessReceivedData(data);
};
```

### 4. 发送命令

```csharp
// 解锁寄存器
await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });

// 加计校准
await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x01, 0x00 });

// 读取磁场 X
await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x3A, 0x00 });

// 读取电量
await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x64, 0x00 });
```

## 协议核心概念

### 数据包格式

BWT901BLE5.0 使用两种 20 字节的数据包：

#### 1. 传感器数据包 (0x55 0x61)

自动推送的实时数据，包含加速度、角速度和角度。

```
0x55 0x61 [AccX] [AccY] [AccZ] [GyroX] [GyroY] [GyroZ] [AngleX] [AngleY] [AngleZ]
```

#### 2. 寄存器响应包 (0x55 0x71)

读取寄存器命令的响应，包含请求的寄存器数据。

```
0x55 0x71 [RegAddr] [Value1] [Value2] [Value3] [Value4] ...
```

### 数据转换

```csharp
// 加速度 (±16g)
double AccX = (short)rawValue / 32768.0 * 16;

// 角速度 (±2000°/s)
double GyroX = (short)rawValue / 32768.0 * 2000;

// 角度 (±180°)
double AngleX = (short)rawValue / 32768.0 * 180;

// 四元数
double Q0 = (short)rawValue / 32768.0;

// 温度 (°C)
double Temperature = (short)rawValue / 100.0;

// 磁场 (uT) - 简化版本
double MagX = (short)rawValue / 120.0;
```

## 常用命令速查表

| 功能 | 命令 |
|------|------|
| 解锁寄存器 | `FF AA 69 88 B5` |
| 保存配置 | `FF AA 00 00 00` |
| 加计校准 | `FF AA 01 01 00` |
| 开始磁场校准 | `FF AA 01 07 00` |
| 结束磁场校准 | `FF AA 01 00 00` |
| 读取磁场 X (0x3A) | `FF AA 27 3A 00` |
| 读取四元数 Q0 (0x51) | `FF AA 27 51 00` |
| 读取电量 (0x64) | `FF AA 27 64 00` |
| 读取温度 (0x40) | `FF AA 27 40 00` |
| 设置回传速率 10Hz | `FF AA 03 06 00` |
| 设置回传速率 50Hz | `FF AA 03 08 00` |

## 完整使用示例

```csharp
using SimpleBWT901BLE;
using System;
using System.Diagnostics;

public class MyApp
{
    private BWT901BLEScanner scanner;
    private BWT901BLEClient client;
    private BWT901BLEProtocolParser parser;
    private BWT901BLEDataProcessor processor;

    public void Start()
    {
        // 1. 创建扫描器
        scanner = new BWT901BLEScanner();
        scanner.OnDeviceFound += OnDeviceFound;
        scanner.StartScan();
        Debug.WriteLine("开始扫描蓝牙设备...");
    }

    private async void OnDeviceFound(string mac, string name, BluetoothLEDevice device)
    {
        // 2. 过滤设备（只连接名称包含 "WT" 的设备）
        if (name != null && name.Contains("WT"))
        {
            Debug.WriteLine($"发现 WitMotion 设备: {name}");
            scanner.StopScan();

            // 3. 创建客户端并连接
            client = new BWT901BLEClient();
            client.OnDataReceived += OnDataReceived;
            client.OnConnectionStatusChanged += OnConnectionStatusChanged;

            bool connected = await client.ConnectAsync(device);

            if (connected)
            {
                Debug.WriteLine("连接成功!");

                // 4. 创建协议解析器
                parser = new BWT901BLEProtocolParser();
                parser.OnSensorDataParsed += OnSensorDataParsed;
                parser.OnRegisterDataParsed += OnRegisterDataParsed;

                // 5. 创建数据处理器（自动读取磁场、四元数、电量等）
                processor = new BWT901BLEDataProcessor(client);
                processor.Start();
            }
        }
    }

    private void OnDataReceived(byte[] data)
    {
        // 6. 将原始数据传递给协议解析器
        parser.ProcessReceivedData(data);
    }

    private void OnSensorDataParsed(SensorData data)
    {
        // 7. 处理传感器数据
        Debug.WriteLine(data.ToString());

        // 在这里可以更新 UI
        // UpdateUI(data);
    }

    private void OnRegisterDataParsed(int regAddress, short[] values)
    {
        // 8. 处理寄存器数据
        processor.ProcessRegisterData(regAddress, values);

        // 访问处理后的数据
        Debug.WriteLine($"温度: {processor.Temperature}°C");
        Debug.WriteLine($"电量: {processor.BatteryPercent}%");
        Debug.WriteLine($"磁场: ({processor.MagX}, {processor.MagY}, {processor.MagZ})uT");
        Debug.WriteLine($"四元数: Q0={processor.Q0}, Q1={processor.Q1}, Q2={processor.Q2}, Q3={processor.Q3}");
    }

    private void OnConnectionStatusChanged(bool isConnected)
    {
        if (!isConnected)
        {
            Debug.WriteLine("设备已断开，重新扫描...");
            scanner.StartScan();
        }
    }

    public void Stop()
    {
        processor?.Stop();
        client?.Disconnect();
        scanner?.StopScan();
    }
}
```

## 高级功能

### 校准传感器

```csharp
// 加计校准（传感器需保持静止）
async void CalibrateAccelerometer()
{
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 }); // 解锁
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x01, 0x00 }); // 校准
    Debug.WriteLine("加计校准完成");
}

// 磁场校准（需绕三轴转动）
async void CalibrateMagneticField()
{
    // 开始校准
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x07, 0x00 });
    Debug.WriteLine("开始磁场校准，请绕 XYZ 三轴各转一圈...");

    // 等待用户转动传感器
    await Task.Delay(20000); // 20 秒

    // 结束校准
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x00, 0x00 });
    Debug.WriteLine("磁场校准完成");
}
```

### 修改传感器配置

```csharp
// 设置回传速率为 50Hz
async void SetDataRate50Hz()
{
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 }); // 解锁
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x03, 0x08, 0x00 }); // 设置
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x00, 0x00, 0x00 }); // 保存
    Debug.WriteLine("回传速率已设置为 50Hz");
}

// 设置带宽为 20Hz
async void SetBandwidth20Hz()
{
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x1F, 0x04, 0x00 });
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x00, 0x00, 0x00 });
    Debug.WriteLine("带宽已设置为 20Hz");
}
```

### 读取特定寄存器

```csharp
// 读取版本号
async void ReadVersionNumber()
{
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x2E, 0x00 });
    Debug.WriteLine("已发送读取版本号命令");
}

// 读取序列号
async void ReadSerialNumber()
{
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x7F, 0x00 });
    await Task.Delay(50);
    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x82, 0x00 });
    Debug.WriteLine("已发送读取序列号命令");
}
```

## 常见问题

### Q1: 找不到设备？

- 确保传感器已开机并在附近
- 检查蓝牙是否已启用
- 确认 `Package.appxmanifest` 中已添加蓝牙权限

### Q2: 连接失败？

- 传感器可能已连接到其他设备，先断开其他连接
- 重启传感器
- 检查 UUID 配置是否正确

### Q3: 收不到数据？

- 确认通知特征已正确启用
- 检查连接状态
- 查看调试输出是否有错误信息

### Q4: 数据解析错误？

- 确认使用 `BitConverter.ToInt16` (Little-Endian)
- 检查数据包是否完整 (20 字节)
- 验证包头是否为 `0x55 0x61` 或 `0x55 0x71`

## 架构说明

示例代码采用模块化设计，包含 6 个核心类：

1. **BWT901BLEScanner** - 蓝牙设备扫描
2. **BWT901BLEClient** - 蓝牙连接和通信
3. **BWT901BLEProtocolParser** - 协议解析
4. **BWT901BLEDataProcessor** - 数据处理和自动读取
5. **SensorData** - 传感器数据模型
6. **BWT901BLEExample** - 完整使用示例

每个类都是独立的，可以根据需要自由组合使用。

## 参考资源

- **详细文档**: `UWP_BLUETOOTH_IMPLEMENTATION.md`
- **示例代码**: `UWP_Example_SimpleBWT901BLE.cs`
- **现有实现**: `/Windows_C#/Wit.Example_BWT901BLE/`
- **协议文档**: https://support-73.gitbook.io/witmotion-sdk/ble-5.0-protocol
- **中文文档**: https://wit-motion.yuque.com/wumwnr/ltst03/rorzux5fl78bswi3

## 技术支持

如有问题，请参考：

1. 仓库中的其他平台实现 (Android, iOS, Python)
2. WitMotion 官方文档
3. Windows UWP 蓝牙 API 文档

---

**祝你使用愉快！**
