using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IOTools
{
    public partial class FormAdamIO : Form
    {

        delegate void UpdateTextEventHandler(string text);  //委托，此为重点    
        RadioButton[] _OUTRadioButton = null;
        RadioButton[] _INRadioButton = null;

        private AdamIO_4150 _adamIO;

        /// <summary>
        /// OUT值可以被用户修改，所以只初始化一次
        /// </summary>
        private bool _isNeedRefreshOUT = true;
        public FormAdamIO()
        {

            InitializeComponent();
            GetLanguageSource();
            Control.CheckForIllegalCrossThreadCalls = false;
            _OUTRadioButton = new RadioButton[] { radioButtonOut0, radioButtonOut1, radioButtonOut2, radioButtonOut3, radioButtonOut4, radioButtonOut5, radioButtonOut6, radioButtonOut7 };
            _INRadioButton = new RadioButton[] { radioButtonIN0, radioButtonIN1, radioButtonIN2, radioButtonIN3, radioButtonIN4, radioButtonIN5, radioButtonIN6 };
            _adamIO = new AdamIO_4150();
        }

        /// <summary>
        /// 获取多语言资源
        /// </summary>
        private void GetLanguageSource()
        {
            //this.Text = Resources.FormAdamIO__IOCardTool;
            //this.buttonDisConnect.Text = Resources.FormAdamIO__DisConnect;
            //this.buttonSend.Text = Resources.FormAdamIO__Send;
            //this.label12.Text = Resources.FormAdamIO__OutCommand;
            //this.buttonConnect.Text = Resources.FormAdamIO__Connect;
            //this.label11.Text = Resources.FormAdamIO__SerialNumber;
        }

        private void FormAdamIO_Load(object sender, EventArgs e)
        {
            _adamIO.ResponeCom += _adamIO_ResponeCom;

            for (int i = 0; i < this._INRadioButton.Length; i++)
            {
                _INRadioButton[i].AutoCheck = false;
            }

            for (int i = 0; i < this._OUTRadioButton.Length; i++)
            {
                _OUTRadioButton[i].AutoCheck = false;
                _OUTRadioButton[i].MouseClick += OUTRadioButton_MouseClick;
            }

            timerRead.Start();
        }

        void OUTRadioButton_MouseClick(object sender, EventArgs e)
        {
            RadioButton btn = sender as RadioButton;
            if (btn != null)
            {
                btn.Checked = !btn.Checked;
            }


            // if (!textBoxCommand.Focused)
            {
                int value = CalcUIOutValue();

                string Command = "#0100" + Convert.ToString(value, 16).PadLeft(2, '0').ToUpper() + "\r";
                textBoxCommand.Text = Command;
            }
            //throw new NotImplementedException();
        }

        private int CalcUIOutValue()
        {
            int value = 0;
            for (int i = 0; i < this._OUTRadioButton.Length; i++)
            {
                int bitValue = this._OUTRadioButton[i].Checked ? 1 : 0;
                value += (bitValue << i);

            }
            return value;
        }

        private void _adamIO_ResponeCom(string msg, string response)
        {
            if (!string.IsNullOrEmpty(response))
            {
                this.BeginInvoke(new Action(delegate
                {
                    richTextBox1.AppendText(string.Format("{0}:\r发送:" + msg + "回复:" + response, DateTime.Now.ToString()));
                    richTextBox1.ScrollToCaret();
                }));

            }

            //_isNeedRefreshOUT = true;
        }

        private void buttonConnect_Click(object sender, EventArgs e)
        {
            string portName = textBoxCom.Text.Trim();
            _adamIO.PortName = portName;

            string error;
            if (!_adamIO.StartConnection(out error))
            {
                MessageBox.Show(error);
            }

            if (_adamIO.IsWorking)
            {
                buttonConnect.Enabled = false;
                buttonDisConnect.Enabled = true;
            }
            else
            {
                buttonConnect.Enabled = true;
                buttonDisConnect.Enabled = false;
            }
        }
        private void buttonDisConnect_Click(object sender, EventArgs e)
        {
            _adamIO.StopConnection();

            if (_adamIO.IsWorking)
            {
                buttonConnect.Enabled = false;
                buttonDisConnect.Enabled = true;
            }
            else
            {
                buttonConnect.Enabled = true;
                buttonDisConnect.Enabled = false;
            }

        }

        private void buttonSend_Click(object sender, EventArgs e)
        {
            if (_adamIO.IsWorking)
            {
                string command = textBoxCommand.Text.Trim();
                //command += "\r";
                _adamIO.WriteCommand(command);

                //_isNeedRefreshOUT = true;
                // Thread.Sleep(1000); //至少等待600ms，
            }
            else
            {
                //MessageBox.Show(Resources.FormAdamIO__OpenSerialFirst);   
            }
        }

        private void timerRead_Tick(object sender, EventArgs e)
        {
            if (_adamIO.LastInputValue != null)
            {
                int value = (int)_adamIO.LastInputValue;
                for (int i = 0; i < _INRadioButton.Length; i++)
                {
                    int bitValue = value % 2;
                    value = value / 2;
                    _INRadioButton[i].Checked = (bitValue == 1);
                }
            }

            if (_adamIO.LastOutputValue != null)
            {
                if (_isNeedRefreshOUT)
                {
                    int value = (int)_adamIO.LastOutputValue;
                    _isNeedRefreshOUT = false;

                    for (int i = 0; i < this._OUTRadioButton.Length; i++)
                    {
                        int bitValue = value % 2;
                        value = value / 2;
                        _OUTRadioButton[i].Checked = (bitValue == 1);
                    }

                }
            }

        }




    }
}
