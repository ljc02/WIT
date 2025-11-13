// ============================================================================
// BWT901BLE5.0 UWP 蓝牙连接简化示例
//
// 本文件包含一个完整的、独立的 UWP 蓝牙连接实现示例
// 使用 Windows UWP API 连接 BWT901BLE5.0 IMU 传感器
//
// 作者: Claude
// 日期: 2025-11-13
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Security.Cryptography;

namespace SimpleBWT901BLE
{
    // ========================================================================
    // 1. 蓝牙扫描器
    // ========================================================================
    public class BWT901BLEScanner
    {
        private BluetoothLEAdvertisementWatcher watcher;

        public event Action<string, string, BluetoothLEDevice> OnDeviceFound;

        public void StartScan()
        {
            watcher = new BluetoothLEAdvertisementWatcher
            {
                ScanningMode = BluetoothLEScanningMode.Active
            };

            // 设置信号强度过滤
            watcher.SignalStrengthFilter.InRangeThresholdInDBm = -80;
            watcher.SignalStrengthFilter.OutOfRangeThresholdInDBm = -90;
            watcher.SignalStrengthFilter.OutOfRangeTimeout = TimeSpan.FromMilliseconds(5000);
            watcher.SignalStrengthFilter.SamplingInterval = TimeSpan.FromMilliseconds(2000);

            watcher.Received += OnAdvertisementReceived;
            watcher.Stopped += (s, e) => Debug.WriteLine("蓝牙扫描已停止");

            watcher.Start();
            Debug.WriteLine("开始扫描蓝牙设备...");
        }

        private async void OnAdvertisementReceived(
            BluetoothLEAdvertisementWatcher sender,
            BluetoothLEAdvertisementReceivedEventArgs args)
        {
            try
            {
                var device = await BluetoothLEDevice.FromBluetoothAddressAsync(args.BluetoothAddress);

                if (device != null && !string.IsNullOrEmpty(device.Name))
                {
                    string mac = ExtractMacAddress(device.DeviceId);
                    OnDeviceFound?.Invoke(mac, device.Name, device);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"设备解析失败: {ex.Message}");
            }
        }

        public void StopScan()
        {
            if (watcher != null && watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started)
            {
                watcher.Stop();
                Debug.WriteLine("停止扫描");
            }
        }

        private string ExtractMacAddress(string deviceId)
        {
            // DeviceId 格式: BluetoothLE#BluetoothLExx:xx:xx:xx:xx:xx-...
            var parts = deviceId.Split('#', '-');
            if (parts.Length >= 2)
            {
                return parts[1].Replace("BluetoothLE", "").Replace(":", "").ToUpper();
            }
            return "";
        }
    }

    // ========================================================================
    // 2. 蓝牙客户端
    // ========================================================================
    public class BWT901BLEClient
    {
        private BluetoothLEDevice device;
        private GattDeviceService service;
        private GattCharacteristic writeCharacteristic;
        private GattCharacteristic notifyCharacteristic;

        // BWT901BLE5.0 UUID 配置
        private const string SERVICE_UUID = "0000ffe5-0000-1000-8000-00805f9a34fb";
        private const string WRITE_UUID = "0000ffe9-0000-1000-8000-00805f9a34fb";
        private const string NOTIFY_UUID = "0000ffe4-0000-1000-8000-00805f9a34fb";

        public event Action<byte[]> OnDataReceived;
        public event Action<bool> OnConnectionStatusChanged;

        public bool IsConnected { get; private set; }

        public async Task<bool> ConnectAsync(BluetoothLEDevice bleDevice)
        {
            try
            {
                device = bleDevice;
                device.ConnectionStatusChanged += OnDeviceConnectionStatusChanged;

                Debug.WriteLine($"正在连接到设备: {device.Name}...");

                // 1. 获取 GATT 服务
                var serviceResult = await device.GetGattServicesForUuidAsync(new Guid(SERVICE_UUID));

                if (serviceResult.Status != GattCommunicationStatus.Success || serviceResult.Services.Count == 0)
                {
                    Debug.WriteLine("获取 GATT 服务失败");
                    return false;
                }

                service = serviceResult.Services[0];
                Debug.WriteLine("GATT 服务获取成功");

                // 2. 获取写特征
                var writeResult = await service.GetCharacteristicsForUuidAsync(new Guid(WRITE_UUID));
                if (writeResult.Status == GattCommunicationStatus.Success && writeResult.Characteristics.Count > 0)
                {
                    writeCharacteristic = writeResult.Characteristics[0];
                    Debug.WriteLine("写特征获取成功");
                }

                // 3. 获取通知特征并启用通知
                var notifyResult = await service.GetCharacteristicsForUuidAsync(new Guid(NOTIFY_UUID));
                if (notifyResult.Status == GattCommunicationStatus.Success && notifyResult.Characteristics.Count > 0)
                {
                    notifyCharacteristic = notifyResult.Characteristics[0];
                    notifyCharacteristic.ValueChanged += OnCharacteristicValueChanged;

                    // 启用通知
                    var descriptorResult = await notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                        GattClientCharacteristicConfigurationDescriptorValue.Notify
                    );

                    if (descriptorResult == GattCommunicationStatus.Success)
                    {
                        Debug.WriteLine("通知特征启用成功");
                    }
                }

                IsConnected = true;
                OnConnectionStatusChanged?.Invoke(true);
                Debug.WriteLine("设备连接成功!");

                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"连接失败: {ex.Message}");
                IsConnected = false;
                return false;
            }
        }

        private void OnDeviceConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            bool connected = sender.ConnectionStatus == BluetoothConnectionStatus.Connected;
            IsConnected = connected;
            OnConnectionStatusChanged?.Invoke(connected);

            Debug.WriteLine($"设备连接状态: {(connected ? "已连接" : "已断开")}");
        }

        private void OnCharacteristicValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            byte[] data;
            CryptographicBuffer.CopyToByteArray(args.CharacteristicValue, out data);

            if (data != null && data.Length > 0)
            {
                OnDataReceived?.Invoke(data);
            }
        }

        public async Task<bool> WriteAsync(byte[] data)
        {
            if (writeCharacteristic == null)
            {
                Debug.WriteLine("写特征未初始化");
                return false;
            }

            try
            {
                var buffer = CryptographicBuffer.CreateFromByteArray(data);
                var result = await writeCharacteristic.WriteValueAsync(buffer, GattWriteOption.WriteWithResponse);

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

            IsConnected = false;
            Debug.WriteLine("设备已断开连接");
        }
    }

    // ========================================================================
    // 3. 协议解析器
    // ========================================================================
    public class BWT901BLEProtocolParser
    {
        private List<byte> buffer = new List<byte>();
        private object lockObject = new object();

        public event Action<SensorData> OnSensorDataParsed;
        public event Action<int, short[]> OnRegisterDataParsed;

        public void ProcessReceivedData(byte[] data)
        {
            lock (lockObject)
            {
                buffer.AddRange(data);

                // 同步到数据包头部
                while (buffer.Count > 2)
                {
                    if (buffer[0] == 0x55 && (buffer[1] == 0x61 || buffer[1] == 0x71))
                    {
                        break;
                    }
                    buffer.RemoveAt(0);
                }

                // 解析完整的 20 字节数据包
                while (buffer.Count >= 20)
                {
                    byte[] packet = buffer.GetRange(0, 20).ToArray();

                    if (packet[0] == 0x55 && packet[1] == 0x61)
                    {
                        // 传感器数据包
                        ParseSensorDataPacket(packet);
                        buffer.RemoveRange(0, 20);
                    }
                    else if (packet[0] == 0x55 && packet[1] == 0x71)
                    {
                        // 寄存器响应包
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

            short[] values = new short[4];
            values[0] = BitConverter.ToInt16(packet, 4);
            values[1] = BitConverter.ToInt16(packet, 6);
            values[2] = BitConverter.ToInt16(packet, 8);
            values[3] = BitConverter.ToInt16(packet, 10);

            OnRegisterDataParsed?.Invoke(regAddress, values);
        }
    }

    // ========================================================================
    // 4. 数据处理器
    // ========================================================================
    public class BWT901BLEDataProcessor
    {
        private BWT901BLEClient client;
        private Dictionary<int, short[]> registerData = new Dictionary<int, short[]>();
        private Thread autoReadThread;
        private bool isRunning;

        public SensorData LatestSensorData { get; private set; }
        public double MagX { get; private set; }
        public double MagY { get; private set; }
        public double MagZ { get; private set; }
        public double Temperature { get; private set; }
        public int BatteryPercent { get; private set; }
        public double Q0 { get; private set; }
        public double Q1 { get; private set; }
        public double Q2 { get; private set; }
        public double Q3 { get; private set; }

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
            Debug.WriteLine("数据处理器已启动");
        }

        public void Stop()
        {
            isRunning = false;
            Debug.WriteLine("数据处理器已停止");
        }

        private async void AutoReadLoop()
        {
            int count = 0;

            while (isRunning)
            {
                try
                {
                    await Task.Delay(100);

                    if (!client.IsConnected)
                        continue;

                    // 读取磁场类型 (仅一次)
                    if (count == 0)
                    {
                        await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x72, 0x00 });
                        await Task.Delay(50);
                    }

                    // 定期读取磁场
                    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x3A, 0x00 });
                    await Task.Delay(50);

                    // 定期读取四元数
                    await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x51, 0x00 });
                    await Task.Delay(50);

                    // 每 50 次读取一次电量和温度
                    if (++count % 50 == 0)
                    {
                        await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x64, 0x00 });
                        await Task.Delay(50);

                        await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x27, 0x40, 0x00 });
                        await Task.Delay(50);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"自动读取异常: {ex.Message}");
                }
            }
        }

        public void ProcessSensorData(SensorData data)
        {
            LatestSensorData = data;
        }

        public void ProcessRegisterData(int regAddress, short[] values)
        {
            registerData[regAddress] = values;

            switch (regAddress)
            {
                case 0x3A: // 磁场 X
                    MagX = Math.Round(values[0] / 120.0, 2);
                    break;

                case 0x3B: // 磁场 Y
                    MagY = Math.Round(values[0] / 120.0, 2);
                    break;

                case 0x3C: // 磁场 Z
                    MagZ = Math.Round(values[0] / 120.0, 2);
                    break;

                case 0x40: // 温度
                    Temperature = Math.Round(values[0] / 100.0, 2);
                    Debug.WriteLine($"温度: {Temperature}°C");
                    break;

                case 0x51: // 四元数 Q0
                    Q0 = Math.Round(values[0] / 32768.0, 5);
                    break;

                case 0x52: // 四元数 Q1
                    Q1 = Math.Round(values[0] / 32768.0, 5);
                    break;

                case 0x53: // 四元数 Q2
                    Q2 = Math.Round(values[0] / 32768.0, 5);
                    break;

                case 0x54: // 四元数 Q3
                    Q3 = Math.Round(values[0] / 32768.0, 5);
                    Debug.WriteLine($"四元数: Q0={Q0}, Q1={Q1}, Q2={Q2}, Q3={Q3}");
                    break;

                case 0x64: // 电量
                    BatteryPercent = ConvertBatteryPercentage(values[0]);
                    Debug.WriteLine($"电量: {BatteryPercent}% (原始值: {values[0]})");
                    break;
            }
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
    }

    // ========================================================================
    // 5. 传感器数据类
    // ========================================================================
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
            return $"Acc: ({AccX:F3}, {AccY:F3}, {AccZ:F3})g | " +
                   $"Gyro: ({GyroX:F1}, {GyroY:F1}, {GyroZ:F1})°/s | " +
                   $"Angle: ({AngleX:F1}, {AngleY:F1}, {AngleZ:F1})°";
        }
    }

    // ========================================================================
    // 6. 主应用示例
    // ========================================================================
    public class BWT901BLEExample
    {
        private BWT901BLEScanner scanner;
        private BWT901BLEClient client;
        private BWT901BLEProtocolParser parser;
        private BWT901BLEDataProcessor processor;

        public void Initialize()
        {
            // 创建扫描器
            scanner = new BWT901BLEScanner();
            scanner.OnDeviceFound += OnDeviceFound;

            // 开始扫描
            scanner.StartScan();
        }

        private async void OnDeviceFound(string mac, string name, BluetoothLEDevice device)
        {
            // 只连接名称包含 "WT" 的设备
            if (name != null && name.Contains("WT"))
            {
                Debug.WriteLine($"发现 WitMotion 设备: {name} ({mac})");

                // 停止扫描
                scanner.StopScan();

                // 创建客户端
                client = new BWT901BLEClient();
                client.OnDataReceived += OnDataReceived;
                client.OnConnectionStatusChanged += OnConnectionStatusChanged;

                // 连接设备
                bool connected = await client.ConnectAsync(device);

                if (connected)
                {
                    // 创建协议解析器
                    parser = new BWT901BLEProtocolParser();
                    parser.OnSensorDataParsed += OnSensorDataParsed;
                    parser.OnRegisterDataParsed += OnRegisterDataParsed;

                    // 创建数据处理器并启动自动读取
                    processor = new BWT901BLEDataProcessor(client);
                    processor.Start();
                }
                else
                {
                    Debug.WriteLine("连接失败，继续扫描...");
                    scanner.StartScan();
                }
            }
        }

        private void OnDataReceived(byte[] data)
        {
            // 将原始数据传递给协议解析器
            parser.ProcessReceivedData(data);
        }

        private void OnSensorDataParsed(SensorData data)
        {
            // 处理传感器数据
            processor.ProcessSensorData(data);

            // 打印数据
            Debug.WriteLine(data.ToString());
        }

        private void OnRegisterDataParsed(int regAddress, short[] values)
        {
            // 处理寄存器数据
            processor.ProcessRegisterData(regAddress, values);
        }

        private void OnConnectionStatusChanged(bool isConnected)
        {
            Debug.WriteLine($"连接状态变化: {(isConnected ? "已连接" : "已断开")}");

            if (!isConnected)
            {
                // 重新开始扫描
                scanner.StartScan();
            }
        }

        public async void SendAccelerationCalibration()
        {
            if (client != null && client.IsConnected)
            {
                // 解锁寄存器
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
                await Task.Delay(50);

                // 发送加计校准命令
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x01, 0x00 });
                Debug.WriteLine("已发送加计校准命令");
            }
        }

        public async void StartMagneticFieldCalibration()
        {
            if (client != null && client.IsConnected)
            {
                // 解锁寄存器
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
                await Task.Delay(50);

                // 开始磁场校准
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x07, 0x00 });
                Debug.WriteLine("已开始磁场校准，请绕传感器 XYZ 三轴各转一圈");
            }
        }

        public async void EndMagneticFieldCalibration()
        {
            if (client != null && client.IsConnected)
            {
                // 解锁寄存器
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x69, 0x88, 0xB5 });
                await Task.Delay(50);

                // 结束磁场校准
                await client.WriteAsync(new byte[] { 0xFF, 0xAA, 0x01, 0x00, 0x00 });
                Debug.WriteLine("已结束磁场校准");
            }
        }

        public void Cleanup()
        {
            processor?.Stop();
            client?.Disconnect();
            scanner?.StopScan();
        }
    }
}
