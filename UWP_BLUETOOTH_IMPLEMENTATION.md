# BWT901BLE5.0 UWP 蓝牙协议实现指南

## 项目概述

本文档详细说明如何使用 **Windows UWP 蓝牙 API** 实现 BWT901BLE5.0 IMU 传感器的蓝牙连接、数据接收和协议解析。

## 目录

1. [协议规范](#协议规范)
2. [UWP 蓝牙 API 架构](#uwp-蓝牙-api-架构)
3. [实现步骤](#实现步骤)
4. [数据解析逻辑](#数据解析逻辑)
5. [完整示例代码](#完整示例代码)

---

## 协议规范

### 蓝牙 UUID 配置

```csharp
Service UUID:  0000ffe5-0000-1000-8000-00805f9a34fb
Write UUID:    0000ffe9-0000-1000-8000-00805f9a34fb
Notify UUID:   0000ffe4-0000-1000-8000-00805f9a34fb
```

### 数据包格式

#### 主动数据包 (0x55 0x61)
传感器自动推送的实时数据，20 字节格式：

```
Byte 0:      0x55 (固定头部)
Byte 1:      0x61 (标识符 - 传感器数据)
Byte 2-3:    加速度 X (16-bit signed)
Byte 4-5:    加速度 Y (16-bit signed)
Byte 6-7:    加速度 Z (16-bit signed)
Byte 8-9:    角速度 X (16-bit signed)
Byte 10-11:  角速度 Y (16-bit signed)
Byte 12-13:  角速度 Z (16-bit signed)
Byte 14-15:  角度 X (16-bit signed)
Byte 16-17:  角度 Y (16-bit signed)
Byte 18-19:  角度 Z (16-bit signed)
```

#### 寄存器响应包 (0x55 0x71)
读取寄存器命令的响应，20 字节格式：

```
Byte 0:      0x55 (固定头部)
Byte 1:      0x71 (标识符 - 寄存器响应)
Byte 2-3:    寄存器地址 (16-bit)
Byte 4-5:    数据值 1 (16-bit signed)
Byte 6-7:    数据值 2 (16-bit signed)
Byte 8-9:    数据值 3 (16-bit signed)
Byte 10-11:  数据值 4 (16-bit signed)
Byte 12-19:  保留
```

### 关键寄存器地址

| 寄存器 | 功能 | 数据解析 |
|--------|------|----------|
| 0x3A | 磁场 X | raw / 120 (或使用磁场类型转换) |
| 0x3B | 磁场 Y | raw / 120 |
| 0x3C | 磁场 Z | raw / 120 |
| 0x40 | 温度 | raw / 100.0 (°C) |
| 0x51 | 四元数 Q0 | raw / 32768.0 |
| 0x52 | 四元数 Q1 | raw / 32768.0 |
| 0x53 | 四元数 Q2 | raw / 32768.0 |
| 0x54 | 四元数 Q3 | raw / 32768.0 |
| 0x64 | 电池电量 | 电压值 (需转换为百分比) |
| 0x72 | 磁场类型 | 用于磁场转换 |
| 0x2E | 版本号低位 | 版本号计算 |
| 0x2F | 版本号高位 | 版本号计算 |

### 数据转换公式

```csharp
// 加速度 (±16g 量程)
double AccX = (short)rawValue / 32768.0 * 16;

// 角速度 (±2000°/s 量程)
double GyroX = (short)rawValue / 32768.0 * 2000;

// 角度 (±180° 量程)
double AngleX = (short)rawValue / 32768.0 * 180;

// 四元数
double Q0 = (short)rawValue / 32768.0;

// 温度
double Temperature = (short)rawValue / 100.0;

// 磁场 (简化版本，实际需根据磁场类型)
double MagX = (short)rawValue / 120.0;
```

### 电池电量百分比映射

```csharp
int rawPower = (short)寄存器0x64的值;

if (rawPower >= 396)      return 100%;
if (rawPower >= 393)      return 90%;
if (rawPower >= 387)      return 75%;
if (rawPower >= 382)      return 60%;
if (rawPower >= 379)      return 50%;
if (rawPower >= 377)      return 40%;
if (rawPower >= 373)      return 30%;
if (rawPower >= 370)      return 20%;
if (rawPower >= 368)      return 15%;
if (rawPower >= 350)      return 10%;
if (rawPower >= 340)      return 5%;
else                      return 0%;
```

### 常用命令

```csharp
// 解锁寄存器 (发送命令前必须先解锁)
byte[] UnlockCommand = { 0xFF, 0xAA, 0x69, 0x88, 0xB5 };

// 保存配置到 FLASH
byte[] SaveCommand = { 0xFF, 0xAA, 0x00, 0x00, 0x00 };

// 读取寄存器 (以读取磁场 X 0x3A 为例)
byte[] ReadMagX = { 0xFF, 0xAA, 0x27, 0x3A, 0x00 };

// 读取四元数 Q0 (0x51)
byte[] ReadQ0 = { 0xFF, 0xAA, 0x27, 0x51, 0x00 };

// 读取电量 (0x64)
byte[] ReadPower = { 0xFF, 0xAA, 0x27, 0x64, 0x00 };

// 读取温度 (0x40)
byte[] ReadTemp = { 0xFF, 0xAA, 0x27, 0x40, 0x00 };

// 加计校准
byte[] AccCalibration = { 0xFF, 0xAA, 0x01, 0x01, 0x00 };

// 开始磁场校准
byte[] StartMagCalibration = { 0xFF, 0xAA, 0x01, 0x07, 0x00 };

// 结束磁场校准
byte[] EndMagCalibration = { 0xFF, 0xAA, 0x01, 0x00, 0x00 };

// 设置回传速率 (10Hz = 0x06, 50Hz = 0x08)
byte[] SetRate10Hz = { 0xFF, 0xAA, 0x03, 0x06, 0x00 };
byte[] SetRate50Hz = { 0xFF, 0xAA, 0x03, 0x08, 0x00 };
```

---

## UWP 蓝牙 API 架构

### 核心命名空间

```csharp
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Security.Cryptography;
```

### 架构组件

1. **BluetoothLEAdvertisementWatcher** - 用于扫描 BLE 设备
2. **BluetoothLEDevice** - 表示 BLE 设备
3. **GattDeviceService** - GATT 服务
4. **GattCharacteristic** - GATT 特征 (读/写/通知)
5. **GattCharacteristicValueChangedEventArgs** - 数据接收事件

---

## 实现步骤

### 第一步：扫描 BLE 设备

```csharp
public class BluetoothScanner
{
    private BluetoothLEAdvertisementWatcher watcher;

    public event Action<string, string, BluetoothLEDevice> OnDeviceFound;

    public void StartScan()
    {
        watcher = new BluetoothLEAdvertisementWatcher();
        watcher.ScanningMode = BluetoothLEScanningMode.Active;

        // 设置信号强度过滤
        watcher.SignalStrengthFilter.InRangeThresholdInDBm = -80;
        watcher.SignalStrengthFilter.OutOfRangeThresholdInDBm = -90;
        watcher.SignalStrengthFilter.OutOfRangeTimeout = TimeSpan.FromMilliseconds(5000);
        watcher.SignalStrengthFilter.SamplingInterval = TimeSpan.FromMilliseconds(2000);

        watcher.Received += OnAdvertisementReceived;
        watcher.Start();
    }

    private async void OnAdvertisementReceived(
        BluetoothLEAdvertisementWatcher sender,
        BluetoothLEAdvertisementReceivedEventArgs args)
    {
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(args.BluetoothAddress);

        if (device != null)
        {
            string mac = ConvertToMacAddress(device.DeviceId);
            string name = device.Name;

            OnDeviceFound?.Invoke(mac, name, device);
        }
    }

    public void StopScan()
    {
        watcher?.Stop();
    }

    private string ConvertToMacAddress(string deviceId)
    {
        // 从 DeviceId 提取 MAC 地址
        // 格式: BluetoothLE#BluetoothLExx:xx:xx:xx:xx:xx-xx:xx:xx:xx:xx:xx
        var parts = deviceId.Split('#', '-');
        if (parts.Length >= 2)
        {
            string macPart = parts[1].Replace("BluetoothLE", "");
            return macPart.Replace(":", "").ToUpper();
        }
        return "";
    }
}
```

### 第二步：连接设备

```csharp
public class BWT901BLEClient
{
    private BluetoothLEDevice device;
    private GattDeviceService service;
    private GattCharacteristic writeCharacteristic;
    private GattCharacteristic notifyCharacteristic;

    private const string SERVICE_UUID = "0000ffe5-0000-1000-8000-00805f9a34fb";
    private const string WRITE_UUID = "0000ffe9-0000-1000-8000-00805f9a34fb";
    private const string NOTIFY_UUID = "0000ffe4-0000-1000-8000-00805f9a34fb";

    public event Action<byte[]> OnDataReceived;
    public event Action<bool> OnConnectionChanged;

    public async Task<bool> ConnectAsync(BluetoothLEDevice bleDevice)
    {
        device = bleDevice;
        device.ConnectionStatusChanged += OnConnectionStatusChanged;

        try
        {
            // 获取 GATT 服务
            var serviceResult = await device.GetGattServicesForUuidAsync(
                new Guid(SERVICE_UUID)
            );

            if (serviceResult.Status != GattCommunicationStatus.Success ||
                serviceResult.Services.Count == 0)
            {
                return false;
            }

            service = serviceResult.Services[0];

            // 获取写特征
            var writeResult = await service.GetCharacteristicsForUuidAsync(
                new Guid(WRITE_UUID)
            );

            if (writeResult.Status == GattCommunicationStatus.Success &&
                writeResult.Characteristics.Count > 0)
            {
                writeCharacteristic = writeResult.Characteristics[0];
            }

            // 获取通知特征
            var notifyResult = await service.GetCharacteristicsForUuidAsync(
                new Guid(NOTIFY_UUID)
            );

            if (notifyResult.Status == GattCommunicationStatus.Success &&
                notifyResult.Characteristics.Count > 0)
            {
                notifyCharacteristic = notifyResult.Characteristics[0];
                notifyCharacteristic.ValueChanged += OnCharacteristicValueChanged;

                // 启用通知
                await notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.Notify
                );
            }

            OnConnectionChanged?.Invoke(true);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"连接失败: {ex.Message}");
            return false;
        }
    }

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        bool isConnected = sender.ConnectionStatus == BluetoothConnectionStatus.Connected;
        OnConnectionChanged?.Invoke(isConnected);
    }

    private void OnCharacteristicValueChanged(
        GattCharacteristic sender,
        GattValueChangedEventArgs args)
    {
        byte[] data;
        CryptographicBuffer.CopyToByteArray(args.CharacteristicValue, out data);
        OnDataReceived?.Invoke(data);
    }

    public async Task<bool> WriteAsync(byte[] data)
    {
        if (writeCharacteristic == null)
            return false;

        try
        {
            var buffer = CryptographicBuffer.CreateFromByteArray(data);
            var result = await writeCharacteristic.WriteValueAsync(
                buffer,
                GattWriteOption.WriteWithResponse
            );

            return result == GattCommunicationStatus.Success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"写入失败: {ex.Message}");
            return false;
        }
    }

    public void Disconnect()
    {
        if (notifyCharacteristic != null)
        {
            notifyCharacteristic.ValueChanged -= OnCharacteristicValueChanged;
        }

        service?.Dispose();
        device?.Dispose();
    }
}
```

### 第三步：协议解析

```csharp
public class BWT901BLEProtocolParser
{
    private List<byte> buffer = new List<byte>();
    private object lockObject = new object();

    public event Action<SensorData> OnSensorDataParsed;

    public void ProcessReceivedData(byte[] data)
    {
        lock (lockObject)
        {
            buffer.AddRange(data);

            // 同步包头 - 查找 0x55 0x61 或 0x55 0x71
            while (buffer.Count > 5)
            {
                if (buffer[0] != 0x55 || (buffer[1] != 0x61 && buffer[1] != 0x71))
                {
                    buffer.RemoveAt(0);
                    continue;
                }

                break;
            }

            // 解析完整的 20 字节数据包
            while (buffer.Count >= 20)
            {
                byte[] packet = buffer.GetRange(0, 20).ToArray();

                if (packet[0] == 0x55 && packet[1] == 0x61)
                {
                    // 解析主动数据包
                    ParseSensorDataPacket(packet);
                    buffer.RemoveRange(0, 20);
                }
                else if (packet[0] == 0x55 && packet[1] == 0x71)
                {
                    // 解析寄存器响应包
                    ParseRegisterPacket(packet);
                    buffer.RemoveRange(0, 20);
                }
                else
                {
                    buffer.RemoveAt(0);
                }
            }
        }
    }

    private void ParseSensorDataPacket(byte[] packet)
    {
        var data = new SensorData();

        // 加速度 (±16g)
        short accXRaw = BitConverter.ToInt16(packet, 2);
        short accYRaw = BitConverter.ToInt16(packet, 4);
        short accZRaw = BitConverter.ToInt16(packet, 6);

        data.AccX = Math.Round(accXRaw / 32768.0 * 16, 3);
        data.AccY = Math.Round(accYRaw / 32768.0 * 16, 3);
        data.AccZ = Math.Round(accZRaw / 32768.0 * 16, 3);

        // 角速度 (±2000°/s)
        short gyroXRaw = BitConverter.ToInt16(packet, 8);
        short gyroYRaw = BitConverter.ToInt16(packet, 10);
        short gyroZRaw = BitConverter.ToInt16(packet, 12);

        data.GyroX = Math.Round(gyroXRaw / 32768.0 * 2000, 3);
        data.GyroY = Math.Round(gyroYRaw / 32768.0 * 2000, 3);
        data.GyroZ = Math.Round(gyroZRaw / 32768.0 * 2000, 3);

        // 角度 (±180°)
        short angleXRaw = BitConverter.ToInt16(packet, 14);
        short angleYRaw = BitConverter.ToInt16(packet, 16);
        short angleZRaw = BitConverter.ToInt16(packet, 18);

        data.AngleX = Math.Round(angleXRaw / 32768.0 * 180, 3);
        data.AngleY = Math.Round(angleYRaw / 32768.0 * 180, 3);
        data.AngleZ = Math.Round(angleZRaw / 32768.0 * 180, 3);

        OnSensorDataParsed?.Invoke(data);
    }

    private void ParseRegisterPacket(byte[] packet)
    {
        int regAddress = BitConverter.ToUInt16(packet, 2);
        short value1 = BitConverter.ToInt16(packet, 4);
        short value2 = BitConverter.ToInt16(packet, 6);
        short value3 = BitConverter.ToInt16(packet, 8);
        short value4 = BitConverter.ToInt16(packet, 10);

        // 根据寄存器地址处理不同的数据
        // 例如：磁场、四元数、温度、电量等
        Debug.WriteLine($"寄存器 0x{regAddress:X2}: {value1}, {value2}, {value3}, {value4}");
    }
}

public class SensorData
{
    public double AccX { get; set; }
    public double AccY { get; set; }
    public double AccZ { get; set; }

    public double GyroX { get; set; }
    public double GyroY { get; set; }
    public double GyroZ { get; set; }

    public double AngleX { get; set; }
    public double AngleY { get; set; }
    public double AngleZ { get; set; }

    public override string ToString()
    {
        return $"Acc: ({AccX:F3}, {AccY:F3}, {AccZ:F3})g\n" +
               $"Gyro: ({GyroX:F3}, {GyroY:F3}, {GyroZ:F3})°/s\n" +
               $"Angle: ({AngleX:F3}, {AngleY:F3}, {AngleZ:F3})°";
    }
}
```

---

## 数据解析逻辑

### 完整的数据处理器

```csharp
public class BWT901BLEDataProcessor
{
    private Dictionary<string, object> dataStore = new Dictionary<string, object>();
    private BWT901BLEClient client;
    private Thread autoReadThread;
    private bool isRunning;

    public BWT901BLEDataProcessor(BWT901BLEClient client)
    {
        this.client = client;
    }

    public void Start()
    {
        isRunning = true;
        autoReadThread = new Thread(AutoReadLoop);
        autoReadThread.IsBackground = true;
        autoReadThread.Start();
    }

    public void Stop()
    {
        isRunning = false;
    }

    private async void AutoReadLoop()
    {
        int count = 0;

        while (isRunning)
        {
            try
            {
                // 读取磁场类型 (仅一次)
                if (!dataStore.ContainsKey("MagType"))
                {
                    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x72, 0x00 });
                    await Task.Delay(20);
                }

                // 定期读取磁场和四元数
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x3A, 0x00 }); // 磁场
                await Task.Delay(50);

                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x51, 0x00 }); // 四元数
                await Task.Delay(50);

                // 每 50 次读取一次电量和温度
                if (++count % 50 == 0)
                {
                    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x64, 0x00 }); // 电量
                    await Task.Delay(50);

                    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x40, 0x00 }); // 温度
                    await Task.Delay(50);
                }

                await Task.Delay(100); // 自动读取间隔
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"自动读取异常: {ex.Message}");
            }
        }
    }

    public void ProcessRegisterData(int regAddress, short[] values)
    {
        switch (regAddress)
        {
            case 0x3A: // 磁场 X
                dataStore["MagX"] = ConvertMagneticField(values[0]);
                break;

            case 0x3B: // 磁场 Y
                dataStore["MagY"] = ConvertMagneticField(values[0]);
                break;

            case 0x3C: // 磁场 Z
                dataStore["MagZ"] = ConvertMagneticField(values[0]);
                break;

            case 0x40: // 温度
                dataStore["Temperature"] = Math.Round(values[0] / 100.0, 2);
                break;

            case 0x51: // 四元数 Q0
                dataStore["Q0"] = Math.Round(values[0] / 32768.0, 5);
                break;

            case 0x52: // 四元数 Q1
                dataStore["Q1"] = Math.Round(values[0] / 32768.0, 5);
                break;

            case 0x53: // 四元数 Q2
                dataStore["Q2"] = Math.Round(values[0] / 32768.0, 5);
                break;

            case 0x54: // 四元数 Q3
                dataStore["Q3"] = Math.Round(values[0] / 32768.0, 5);
                break;

            case 0x64: // 电量
                dataStore["PowerPercent"] = ConvertBatteryPercentage(values[0]);
                dataStore["PowerRaw"] = values[0];
                break;

            case 0x72: // 磁场类型
                dataStore["MagType"] = values[0];
                break;
        }
    }

    private double ConvertMagneticField(short rawValue)
    {
        // 简化版本，实际应根据磁场类型转换
        return Math.Round(rawValue / 120.0, 2);
    }

    private int ConvertBatteryPercentage(short rawPower)
    {
        if (rawPower >= 396) return 100;
        if (rawPower >= 393) return 90;
        if (rawPower >= 387) return 75;
        if (rawPower >= 382) return 60;
        if (rawPower >= 379) return 50;
        if (rawPower >= 377) return 40;
        if (rawPower >= 373) return 30;
        if (rawPower >= 370) return 20;
        if (rawPower >= 368) return 15;
        if (rawPower >= 350) return 10;
        if (rawPower >= 340) return 5;
        return 0;
    }

    public T GetData<T>(string key)
    {
        if (dataStore.ContainsKey(key))
        {
            return (T)dataStore[key];
        }
        return default(T);
    }
}
```

---

## 完整示例代码

### 使用示例

```csharp
public class MainViewModel
{
    private BluetoothScanner scanner;
    private BWT901BLEClient client;
    private BWT901BLEProtocolParser parser;
    private BWT901BLEDataProcessor processor;

    public async void Initialize()
    {
        // 1. 创建扫描器
        scanner = new BluetoothScanner();
        scanner.OnDeviceFound += OnDeviceFound;
        scanner.StartScan();
    }

    private async void OnDeviceFound(string mac, string name, BluetoothLEDevice device)
    {
        // 过滤设备名称 (例如：只连接名称包含 "WT" 的设备)
        if (name != null && name.Contains("WT"))
        {
            Debug.WriteLine($"发现设备: {name} ({mac})");

            // 2. 创建客户端并连接
            client = new BWT901BLEClient();
            client.OnDataReceived += OnDataReceived;
            client.OnConnectionChanged += OnConnectionChanged;

            bool connected = await client.ConnectAsync(device);

            if (connected)
            {
                Debug.WriteLine("连接成功!");

                // 3. 创建协议解析器
                parser = new BWT901BLEProtocolParser();
                parser.OnSensorDataParsed += OnSensorDataParsed;

                // 4. 创建数据处理器 (自动读取寄存器)
                processor = new BWT901BLEDataProcessor(client);
                processor.Start();
            }
        }
    }

    private void OnDataReceived(byte[] data)
    {
        // 将接收到的数据传递给协议解析器
        parser.ProcessReceivedData(data);
    }

    private void OnSensorDataParsed(SensorData data)
    {
        // 处理解析后的传感器数据
        Debug.WriteLine(data.ToString());

        // 更新 UI
        UpdateUI(data);
    }

    private void OnConnectionChanged(bool isConnected)
    {
        Debug.WriteLine($"连接状态: {(isConnected ? "已连接" : "已断开")}");
    }

    private void UpdateUI(SensorData data)
    {
        // 在 UI 线程更新界面
        // ...
    }

    public async void SendCalibrationCommand()
    {
        // 解锁寄存器
        await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
        await Task.Delay(50);

        // 发送加计校准命令
        await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x01, 0x00 });
    }

    public void Cleanup()
    {
        processor?.Stop();
        client?.Disconnect();
        scanner?.StopScan();
    }
}
```

---

## 项目配置

### 需要的 NuGet 包

无需额外 NuGet 包，UWP 蓝牙 API 是 Windows SDK 的一部分。

### Package.appxmanifest 配置

```xml
<Capabilities>
  <DeviceCapability Name="bluetooth" />
</Capabilities>
```

### 最低 Windows 版本

- **最低版本**: Windows 10, version 1809 (10.0; Build 17763)
- **目标版本**: Windows 10, version 2004 (10.0; Build 19041) 或更高

---

## 参考资源

### 官方文档

- **协议文档**: https://support-73.gitbook.io/witmotion-sdk/ble-5.0-protocol
- **中文文档**: https://wit-motion.yuque.com/wumwnr/ltst03/rorzux5fl78bswi3

### UWP 蓝牙 API 文档

- Windows.Devices.Bluetooth: https://docs.microsoft.com/en-us/uwp/api/windows.devices.bluetooth
- GATT 协议: https://docs.microsoft.com/en-us/uwp/api/windows.devices.bluetooth.genericattributeprofile

### 现有实现参考

- **Android (Java)**: `/Android_Java/wit-example-ble5/`
- **iOS (Swift)**: `/IOS_swift/WitSDK/`
- **Python**: `/Python/BWT901BLE5.0_python_sdk/`
- **Windows C#**: `/Windows_C#/Wit.Example_BWT901BLE/`

---

## 常见问题

### Q1: 为什么收不到数据？

1. 检查是否正确启用了通知 (Notify)
2. 确认 UUID 是否正确
3. 检查设备是否在范围内且已连接

### Q2: 数据解析错误？

1. 确认使用 Little-Endian 字节序 (`BitConverter.ToInt16`)
2. 检查数据包是否完整 (20 字节)
3. 验证包头是否为 `0x55 0x61` 或 `0x55 0x71`

### Q3: 如何提高数据传输速率？

1. 使用 `WriteWithoutResponse` 代替 `WriteWithResponse`
2. 减少自动读取的频率
3. 调整传感器回传速率 (寄存器 0x03)

### Q4: 蓝牙连接不稳定？

1. 检查信号强度过滤设置
2. 增加重连逻辑
3. 处理 `ConnectionStatusChanged` 事件

---

## 许可证

本实现基于 WitMotion 官方 SDK，遵循相应的开源协议。

---

**作者**: Claude
**日期**: 2025-11-13
**版本**: 1.0
