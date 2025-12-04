using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;


namespace CurrentNetworkApp
{
    public partial class Form : DevExpress.XtraEditors.XtraForm
    {

        public Form()
        {
            DevExpress.LookAndFeel.UserLookAndFeel.Default.SetSkinStyle(SkinStyle.DevExpressDark);
            InitializeComponent();
        }
        private Timer timer;
        public static string FolderPath = ConfigurationManager.AppSettings["FolderPath"];
        private void LoadIPData()
        {
            string filePath = Path.Combine(FolderPath, "ip_data.json");

            if (!File.Exists(filePath))
            {
                listBox1.Items.Clear();
                listBox1.Items.Add("Waiting for Node.js data...");
                return;
            }

            string json = File.ReadAllText(filePath);
            var data = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);

            listBox1.Items.Clear();
            listBox1.Items.Add("                        Your Local IP Addresses");

            foreach (var item in data)
            {
                listBox1.Items.Add($"{item.Key}: {item.Value}");
            }
        }
        private void Timer_Tick(object sender, EventArgs e)
        {
            LoadIPData();
        }

        private void Form_Load(object sender, EventArgs e)
        {
            timer = new Timer();
            timer.Interval = 30000; // every 30 seconds
            timer.Tick += Timer_Tick;
            timer.Start();
            LoadIPData();
        }

        private void listBox1_SelectedIndexChanged(object sender, EventArgs e)
        {

        }
    }
}
