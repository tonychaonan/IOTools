using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace IOTools
{
    public class AdamIO_4150
    {
        /// <summary>
        /// 查询指令，工作线程会定制发送
        /// </summary>
        private readonly string InquireCMD = null;
        
        public enum DataBits
        {
            Bit0 = 0x0001,
            Bit1 = 0x0002,
            Bit2 = 0x0004,
            Bit3 = 0x0008,
            Bit4 = 0x0010,
            Bit5 = 0x0020,
            Bit6 = 0x0040,
            Bit7 = 0x0080,
        }

        public delegate void RunTaskHandle(int tasknumber);
        public delegate void MessageCom(string msg, string response);

        /// <summary>
        /// IO卡地址
        /// </summary>
        private readonly string _address = "01";

        /// <summary>
        /// IO卡串口连接
        /// </summary>
        private SerialPort _serialPort = null;

        /// <summary>
        /// 输入数据处理锁
        /// </summary>
        private object _serialLock = new object();

        /// <summary>
        /// 上一次输入字符串
        /// </summary>
        private int? _lastInputValue = null;

        /// <summary>
        /// 上次查询的DI口值
        /// </summary>
        public int? LastInputValue
        {
            get { return _lastInputValue; }
            set { _lastInputValue = value; }
        }
        
        /// <summary>
        /// 上次查询的DO口值
        /// </summary>
        private int? _lastOutputValue = null;

        /// <summary>
        /// 上次查询的DO口值
        /// </summary>
        public int? LastOutputValue
        {
            get { return _lastOutputValue; }
            set { _lastOutputValue = value; }
        }
      
        public event RunTaskHandle RunTask;
        public event EventHandler PauseTask;
        public event EventHandler StopTask;
        public event MessageCom ResponeCom;

        /// <summary>
        /// 工作线程
        /// </summary>
        private Thread _workThread = null;
        /// <summary>
        /// 需要发送给串口的消息队列
        /// </summary>
        private Queue<string> _commandQueue = new Queue<string>();

        /// <summary>
        /// 串口号
        /// </summary>
        private string _COM = "COM6";
       
        /// <summary>
        /// 工作线程是否开启
        /// </summary>
        public bool IsWorking { get; set; }

        public AdamIO_4150()
        {
            _address = "01";
            InquireCMD = "$" + _address + "6" + "\r";
        }
        /// <summary>
        /// 串口号
        /// </summary>
        public string PortName
        {
            get { return _COM; }
            set
            {
                if (_serialPort != null && _serialPort.IsOpen && _serialPort.PortName != value)
                {
                    _serialPort.Close();
                    _serialPort.PortName = value;
                    _serialPort.Open();
                }

                _COM = value;
            }
        }

        #region Event

        /// <summary>
        /// 消息反馈，不包括自动的查询指令
        /// </summary>
        /// <param name="msg"></param>
        /// <param name="response"></param>
        public void OnResponeCom(string msg,string response)
        {
            if (ResponeCom != null) ResponeCom(msg, response);
        }
        
        /// <summary>
        /// 运行任务
        /// </summary>
        /// <param name="index">任务索引号</param>
        public void OnRunTask(int index)
        {
            if (RunTask != null) RunTask(index);
        }
      
        //结束任务
        public void OnStopTask()
        {
            if (StopTask != null) StopTask(null, null);
        }
        
        /// <summary>
        /// 暂停任务
        /// </summary>
        public void OnPauseTask()
        {
            if (PauseTask != null) PauseTask(null, null);
        } 

        #endregion

        /// <summary>
        /// 开启串口通讯，启动线程
        /// </summary>
        /// <param name="error"></param>
        /// <returns></returns>
        public bool StartConnection(out string error)
        {
            try
            {
                lock (_serialLock)
                {
                    if (_serialPort != null && _serialPort.PortName != _COM)
                    {
                        _serialPort.Close();
                        _serialPort = null;
                    }

                    if (_serialPort == null)
                    {
                        _serialPort = new SerialPort();
                        _serialPort.PortName = _COM;
                        _serialPort.Parity = Parity.None;
                        _serialPort.StopBits = StopBits.One;
                        _serialPort.DataBits = 8;
                        _serialPort.BaudRate = 115200;

                        // _serialPort.DataReceived += _serialPort_DataReceived;
                    }

                    if (_serialPort.IsOpen == false)
                    {
                        _serialPort.Open();

                        _serialPort.Write(InquireCMD);

                        Thread.Sleep(1000);
                        string receive = _serialPort.ReadExisting();
                        if(string.IsNullOrEmpty(receive))
                        {
                            throw new  Exception("串口通信失败，查询指令返回值为空！");
                        }
                    }
                }

                if (!IsWorking)
                {
                    if (_workThread != null)
                    {
                        error = "线程已经启动!";
                    }
                    if (_workThread == null)
                    {
                        _workThread = new Thread(new ThreadStart(DoWork));
                        _workThread.IsBackground = true;
                        _workThread.Start();
                    }

                }
             
                error = string.Empty;
                IsWorking = true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                if(_serialPort!=null)
                {
                    _serialPort.Close();
                    _serialPort = null;
                }

                //logHelper
                IsWorking = false;
            }

            return IsWorking;
        }

        /// <summary>
        /// 断开连接
        /// </summary>
        public void StopConnection()
        {
            //停止线程
            if (_workThread != null)
            {
                _workThread.Abort();
                _workThread = null;
            }

            lock (_serialLock)
            {
                if (_serialPort != null && _serialPort.IsOpen)
                {
                    //关闭串口
                    _serialPort.Close();
                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
            IsWorking = false;
        }

        /// <summary>
        /// 工作线程，循环执行_commandQueue中的指令，空闲时调用查询指令
        /// </summary>
        private void DoWork()
        {
            string msg;
            
            while (true)
            {
                try
                {
                    //空闲事件发送查询指令
                    msg = InquireCMD;

                    bool isQueueMsg = false;
                    if (_commandQueue.Count > 0)
                    {     //如果队列有其他指令，发送其他指令
                        lock (((ICollection)_commandQueue).SyncRoot)
                        {
                            msg = _commandQueue.Dequeue();
                            isQueueMsg = true;
                        }
                    }

                    if (_serialPort.IsOpen)
                    {
                        //处理信息
                        if (msg != null)
                        {
                            lock (_serialLock)
                            {
                                //_serialPort.Write(msg);
                                SendHexCommand(msg);
                            }

                            string response = string.Empty;
                            int numExceed = 0;
                            while (response == string.Empty)
                            {
                                Thread.Sleep(300);
                                lock (_serialLock)
                                {
                                    response = _serialPort.ReadExisting();
                                }

                                numExceed++;
                                if (numExceed > 10) break;
                            }

                            if (!string.IsNullOrEmpty(response))
                            {
                                ExcuteReceive(msg, response);
                                if(isQueueMsg)
                                {
                                    OnResponeCom(msg, response);
                                }
                            }
                            else
                            {

                            }
                        }
                    }

                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex.Message);
                }

                Thread.Sleep(100);
            }
        }
      
        #region AdamIO 命令

        /// <summary>
        /// 解析读取串口的字符串，目前只有查询指令需要解析
        /// </summary>
        private void ExcuteReceive(string command, string response)
        {
            if (response.Length <= 0) return;


            if (response[0] == '!')  //'!'指令正确接收的反馈
            {
                string commandInfo = "$" + this._address + "6" + "\r";

                if (command == commandInfo) // 查询指令
                {
                    if (response.Length != 8) return;

                    string strOut = response.Substring(1, 2);
                    string strIn = response.Substring(3, 2);

                    int outputValue = Convert.ToInt32(strOut, 16);
                    int inputValue = Convert.ToInt32(strIn, 16);
                    if (_lastInputValue == null) _lastInputValue = inputValue;
                    if (_lastOutputValue == null) _lastOutputValue = outputValue;

                    if ((_lastInputValue & (int)DataBits.Bit0) == 0 && (inputValue & (int)DataBits.Bit0) == 1) //IN0 从0变1
                    {
                        int index = (inputValue >> 3) & 0x0F; // 取IN6~3 4位
                        OnRunTask(index);
                    }

                    if ((_lastInputValue & (int)DataBits.Bit1) == 0 && (inputValue & (int)DataBits.Bit1) == 1) //IN1 从0变1
                    {
                        OnPauseTask();
                    }

                    if ((_lastInputValue & (int)DataBits.Bit2) == 0 && (inputValue & (int)DataBits.Bit2) == 1) //IN2 从0变1
                    {
                        OnStopTask();
                    }

                    _lastInputValue = inputValue;
                    _lastOutputValue = outputValue;

                }
            }
            else if (response[0] == '?') //错误信息的反馈
            {

            }
            else if (response[0] == '>') //正确的反馈
            {

            }
        }

        /// <summary>
        /// 写单个out
        /// </summary>
        /// <param name="bit">bit位,只有8个out位</param>
        /// <param name="bitValue">bit位的值，只能是0或1</param>
        private void WriteDOBit(DataBits bit, int bitValue)
        {
            if (bitValue != 0 && bitValue != 1) return;

            string command = "#" + _address;
            command += "1"; //单独对一位赋值

            int indexBit = ConvertBitToIndex(bit);
            if (indexBit > 8) return;

            command += indexBit.ToString();
            command += bitValue.ToString("00");
            command += "\r";
         
            _commandQueue.Enqueue(command);
        }

        /// <summary>
        /// 写全部8个DO口，
        /// </summary>
        /// <param name="value"></param>
        private void WriteDOAllBits(int value)
        {
            if (value < 0 || value > 0xFF) return;

            string command = "#" + _address + "00" + Convert.ToString(value, 16).PadLeft(2, '0') .ToUpper()+ "\r";

            _commandQueue.Enqueue(command);
        }

        /// <summary>
        /// 计算bit位是第几位
        /// </summary>
        /// <param name="bit">bit位</param>
        /// <returns>第几位</returns>
        private static int ConvertBitToIndex(DataBits bit)
        {
            int indexBit = 0;
            int value = (int)bit;
            while (value != 0)
            {
                value = (value >> 1);
                indexBit++;
            }

            return indexBit - 1;
        }

        /// <summary>
        /// 写入任务载入结果，out2 
        /// </summary>
        /// <param name="isOK"></param>
        public void WriteLoadTaskResult(bool isOK)
        {
            WriteDOBit(DataBits.Bit2, isOK ? 0 : 1);
        }

        /// <summary>
        /// 写入任务结果NGOK，out1,OK=0,NG=1,如果NG，输出level out5~8
        /// </summary>
        /// <param name="isOK"></param>
        public void WriteTaskResult(bool isOK, int level)
        {
            int value = level << 4; // 高4位
            value += (isOK ? 0 : 1) << 1;
            value += 1;

            value = value & 0xFF; // 只能传递8位

            WriteDOAllBits(value);
        }

        /// <summary>
        /// 写入任务运行状态，out0,运行中0，运行结束1
        /// </summary>
        /// <param name="isRunning"></param>
        public void WriteTaskRunStatus(bool isRunning)
        {
            WriteDOBit(DataBits.Bit0, isRunning ? 0 : 1);

        }

        public void WriteCommand(string command)
        {
            if (!string.IsNullOrEmpty(command ))
            {
                _commandQueue.Enqueue(command);
            }
        }

        /// <summary>
        /// 将十六进制字符串转换为字节数组
        /// </summary>
        /// <param name="hexString">十六进制字符串，如 "09 04 07 D0 00 01 30 0F" 或 "090407D0000130OF"</param>
        /// <returns>字节数组</returns>
        private byte[] HexStringToBytes(string hexString)
        {
            // 移除空格和其他分隔符
            hexString = hexString.Replace(" ", "").Replace("-", "").Replace("0x", "").Replace("0X", "");
            
            if (hexString.Length % 2 != 0)
            {
                throw new ArgumentException("十六进制字符串长度必须是偶数");
            }
            
            byte[] bytes = new byte[hexString.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hexString.Substring(i * 2, 2), 16);
            }
            
            return bytes;
        }

        /// <summary>
        /// 将字节数组转换为十六进制字符串
        /// </summary>
        /// <param name="bytes">字节数组</param>
        /// <returns>十六进制字符串，如 "09 04 02 00 31"</returns>
        private string BytesToHexString(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return string.Empty;
            
            return BitConverter.ToString(bytes).Replace("-", " ");
        }

        /// <summary>
        /// 发送十六进制指令并等待响应
        /// </summary>
        /// <param name="hexCommand">十六进制指令字符串，如 "09 04 07 D0 00 01 30 0F"</param>
        /// <param name="timeoutMs">超时时间（毫秒），默认3000ms</param>
        /// <returns>响应的十六进制字符串</returns>
        public string SendHexCommand(string hexCommand, int timeoutMs = 3000)
        {
            if (string.IsNullOrEmpty(hexCommand)) 
                return string.Empty;
            
            try
            {
                byte[] commandBytes = HexStringToBytes(hexCommand);
                byte[] responseBytes = null;
                
                lock (_serialLock)
                {
                    if (_serialPort != null && _serialPort.IsOpen)
                    {
                        // 清空输入输出缓冲区
                        _serialPort.DiscardInBuffer();
                        _serialPort.DiscardOutBuffer();
                        
                        // 发送命令
                        _serialPort.Write(commandBytes, 0, commandBytes.Length);
                        
                        // 等待响应
                        int waitTime = 0;
                        int checkInterval = 50; 
                        
                        while (waitTime < timeoutMs)
                        {
                            Thread.Sleep(checkInterval);
                            waitTime += checkInterval;
                            
                            int bytesToRead = _serialPort.BytesToRead;
                            if (bytesToRead > 0)
                            {
                                responseBytes = new byte[bytesToRead];
                                _serialPort.Read(responseBytes, 0, bytesToRead);
                                break;
                            }
                        }
                    }
                }
                
                // 将响应转换为十六进制字符串
                if (responseBytes != null && responseBytes.Length > 0)
                {
                    return BytesToHexString(responseBytes);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("发送十六进制命令失败: " + ex.Message);
            }
            
            return string.Empty;
        }

        /// <summary>
        /// 发送十六进制字节数组
        /// </summary>
        /// <param name="bytes">要发送的字节数组</param>
        /// <returns>是否发送成功</returns>
        public bool SendHexBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return false;
            
            try
            {
                lock (_serialLock)
                {
                    if (_serialPort != null && _serialPort.IsOpen)
                    {
                        _serialPort.DiscardInBuffer();
                        _serialPort.DiscardOutBuffer();
                        _serialPort.Write(bytes, 0, bytes.Length);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("发送字节数组失败: " + ex.Message);
            }
            
            return false;
        }

        /// <summary>
        /// 发送十六进制字节数组并等待响应
        /// </summary>
        /// <param name="bytes">要发送的字节数组</param>
        /// <param name="timeoutMs">超时时间（毫秒）</param>
        /// <returns>响应的字节数组</returns>
        public byte[] SendHexBytesAndWaitResponse(byte[] bytes, int timeoutMs = 3000)
        {
            if (bytes == null || bytes.Length == 0)
                return null;
            
            try
            {
                byte[] responseBytes = null;
                
                lock (_serialLock)
                {
                    if (_serialPort != null && _serialPort.IsOpen)
                    {
                        // 清空缓冲区
                        _serialPort.DiscardInBuffer();
                        _serialPort.DiscardOutBuffer();
                        
                        // 发送命令
                        _serialPort.Write(bytes, 0, bytes.Length);
                        
                        // 等待响应
                        int waitTime = 0;
                        int checkInterval = 50;
                        
                        while (waitTime < timeoutMs)
                        {
                            Thread.Sleep(checkInterval);
                            waitTime += checkInterval;
                            
                            int bytesToRead = _serialPort.BytesToRead;
                            if (bytesToRead > 0)
                            {
                                responseBytes = new byte[bytesToRead];
                                _serialPort.Read(responseBytes, 0, bytesToRead);
                                break;
                            }
                        }
                    }
                }
                
                return responseBytes;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("发送字节数组并等待响应失败: " + ex.Message);
                return null;
            }
        }

        #endregion
    }
}
