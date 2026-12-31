using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using CenteredMessagebox;
using myHomeEnergyHub.Data;
using Newtonsoft.Json;
using System.Globalization;


namespace myHomeEnergyHub
{
    public partial class Form1 : Form
    {
        private bool updatingDateLists = false;


        public Form1()
        {
            InitializeComponent();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            Text += " : v" + Assembly.GetExecutingAssembly().GetName().Version; // put in the version number

            Database.Initialize();

            cmbobx_hour_from.SelectedIndex = 0;
            cmbobx_hour_to.SelectedIndex = 0;
            cmbobx_minute_from.SelectedIndex = 0;
            cmbobx_minute_to.SelectedIndex = 0;
        }

        private void btn_close_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void btn_fill_data_Click(object sender, EventArgs e)
        {

            PrivateData.FillData(txtbx_api_key, txtbx_electric_serial_num,
                txtbx_electric_import_mpan, txtbx_electric_export_mpan,
                txtbx_gas_serial_num, txtbx_gas_mprn, txtbx_foxess_api_key,
                txtbx_foxess_device_id, txtbx_longitude, txtbx_latitude);
        }

        // check co-ordinates are valid
        private bool TryGetCoordinates(
            out double latitude,
            out double longitude)
        {
            latitude = 0;
            longitude = 0;

            string latText = txtbx_latitude.Text.Trim();
            string lonText = txtbx_longitude.Text.Trim();

            bool validLat = double.TryParse(
                latText,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out latitude);

            bool validLon = double.TryParse(
                lonText,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out longitude);

            if (!validLat || !validLon)
                return false;

            if (double.IsNaN(latitude) ||
                double.IsInfinity(latitude) ||
                double.IsNaN(longitude) ||
                double.IsInfinity(longitude))
                return false;

            if (latitude < -90 || latitude > 90)
                return false;

            if (longitude < -180 || longitude > 180)
                return false;

            return true;
        }

        private async void btnDownloadElectric_Click(object sender, EventArgs e)
        {
            try
            {
                var apiKey = txtbx_api_key.Text;

                DateTime from = BuildDateTime(dtPicker_date_from, cmbobx_hour_from, cmbobx_minute_from);
                DateTime to = BuildDateTime(dtPicker_date_to, cmbobx_hour_to, cmbobx_minute_to);


                var client = new OctopusClient(apiKey);

                ConsumptionItem[] importData = new ConsumptionItem[0];
                ConsumptionItem[] exportData = new ConsumptionItem[0];

                // IMPORT
                if (rdoImport.Checked || rdoBoth.Checked)
                {
                    var urlImport = BuildElectricUrl(
                        txtbx_electric_import_mpan.Text,
                        txtbx_electric_serial_num.Text,
                        from,
                        to);

                    var dataImport = await client.GetConsumptionAsync(urlImport);
                    importData = dataImport.results;
                }

                // EXPORT
                if (rdoExport.Checked || rdoBoth.Checked)
                {
                    var urlExport = BuildElectricUrl(
                        txtbx_electric_export_mpan.Text,
                        txtbx_electric_serial_num.Text,
                        from,
                        to);

                    var dataExport = await client.GetConsumptionAsync(urlExport);
                    exportData = dataExport.results;
                }


                // Merge into Import/Export columns
                var merged = MergeImportExport(importData, exportData);

                MessageBox.Show(
                    $"Download completed successfully.\n\n" +
                    $"Import readings: {importData.Length}\n" +
                    $"Export readings: {exportData.Length}\n" +
                    $"Combined intervals: {merged.Count}",
                    "Octopus Download",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                Database.overwriteMode = OverwriteChoice.Ask; //reset

                foreach (var row in merged)
                {
                    Database.InsertElectricity(row);
                }

                dgvElectric.DataSource = merged;

                //----------------------------------------------------------------
                // Debug
                //----------------------------------------------------------------

                rchtxtbx_output.AppendText("Import\n");
                foreach (var row in importData)
                {
                    rchtxtbx_output.AppendText(row.interval_start + " : " + row.consumption + "\n");
                }

                rchtxtbx_output.AppendText("\nExport\n");
                foreach (var row in exportData)
                {
                    rchtxtbx_output.AppendText(row.interval_start + " : " + row.consumption + "\n");
                }

                rchtxtbx_output.AppendText($"\n\nImport readings: {importData.Length}\n" +
                                           $"Export readings: {exportData.Length}\n" +
                                           $"Combined intervals: {merged.Count}\n\n");

                rchtxtbx_output.AppendText("\nMerged\n");
                foreach (var row in merged)
                {
                    rchtxtbx_output.AppendText(row.interval_start + " : E: " + row.Export + " : I: " + row.Import + "\n");
                }

            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message);
            }
        }


        private async void btnDownloadGas_Click(object sender, EventArgs e)
        {
            var apiKey = txtbx_api_key.Text;
            var mprn = txtbx_gas_mprn.Text;
            var serial = txtbx_gas_serial_num.Text;

            DateTime from = BuildDateTime(dtPicker_date_from, cmbobx_hour_from, cmbobx_minute_from);
            DateTime to = BuildDateTime(dtPicker_date_to, cmbobx_hour_to, cmbobx_minute_to);

            var client = new OctopusClient(apiKey);
            var url = BuildGasUrl(mprn, serial, from, to);

            var gasData = await client.GetConsumptionAsync(url);

            MessageBox.Show(
                $"Download completed successfully.\n\n" +
                $"Gas readings: {gasData.results.Length}",
                "Octopus Download",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            Database.overwriteMode = OverwriteChoice.Ask; //reset
            foreach (var row in gasData.results) // add to database
            {
                Database.InsertGas(row);
            }

            dgvGas.DataSource = gasData.results;
        }

        private string ToOctopusUtc(DateTime localDate)
        {
            TimeZoneInfo uk =
                TimeZoneInfo.FindSystemTimeZoneById(
                    "GMT Standard Time");

            DateTime unspecified = DateTime.SpecifyKind(
                localDate, DateTimeKind.Unspecified);

            if (uk.IsInvalidTime(unspecified))
            {
                throw new ArgumentException(
                    "The selected time does not exist because " +
                    "the clocks change on this date.");
            }

            if (uk.IsAmbiguousTime(unspecified))
            {
                throw new ArgumentException(
                    "The selected time occurs twice because " +
                    "the clocks change on this date. " +
                    "Please select an unambiguous time.");
            }

            DateTime utc = TimeZoneInfo.ConvertTimeToUtc(
                unspecified, uk);

            return utc.ToString(
                "yyyy-MM-ddTHH:mm:ssZ",
                System.Globalization.CultureInfo.InvariantCulture);
        }

        private DateTime GetInclusiveApiEnd(DateTime from, DateTime to)
        {
            if (to <= from)
            {
                throw new ArgumentException(
                    "The end date and time must be after the start.");
            }

            return to.AddSeconds(-1);
        }

        private string BuildElectricUrl(
            string mpan,
            string serial,
            DateTime from,
            DateTime to)
        {
            return
                $"https://api.octopus.energy/v1/electricity-meter-points/" +
                $"{mpan}/meters/{serial}/consumption/" +
                $"?period_from={ToOctopusUtc(from)}" +
                $"&period_to={ToOctopusUtc(GetInclusiveApiEnd(from, to))}" +
                $"&page_size=1000" +
                $"&order_by=period";
        }

        private string BuildGasUrl(
            string mprn,
            string serial,
            DateTime from,
            DateTime to)
        {
            return
                $"https://api.octopus.energy/v1/gas-meter-points/" +
                $"{mprn}/meters/{serial}/consumption/" +
                $"?period_from={ToOctopusUtc(from)}" +
                $"&period_to={ToOctopusUtc(GetInclusiveApiEnd(from, to))}" +
                $"&page_size=1000" +
                $"&order_by=period";
        }

        private DateTime BuildDateTime(DateTimePicker date, ComboBox hour, ComboBox minute)
        {
            int h = int.Parse(hour.SelectedItem.ToString());
            int m = int.Parse(minute.SelectedItem.ToString());

            return new DateTime(
                date.Value.Year,
                date.Value.Month,
                date.Value.Day,
                h,
                m,
                0
            );
        }

        private List<CombinedConsumption> MergeImportExport(
            ConsumptionItem[] importData,
            ConsumptionItem[] exportData)
        {
            var combined = new Dictionary<DateTime, CombinedConsumption>();

            // Process import data
            foreach (var item in importData)
            {
                if (!combined.ContainsKey(item.interval_start))
                {
                    combined[item.interval_start] = new CombinedConsumption
                    {
                        interval_start = item.interval_start,
                        interval_end = item.interval_end
                    };
                }

                combined[item.interval_start].Import = item.consumption;
            }

            // Process export data
            foreach (var item in exportData)
            {
                if (!combined.ContainsKey(item.interval_start))
                {
                    combined[item.interval_start] = new CombinedConsumption
                    {
                        interval_start = item.interval_start,
                        interval_end = item.interval_end
                    };
                }

                combined[item.interval_start].Export = item.consumption;
            }

            return combined.Values
                .OrderBy(x => x.interval_start)
                .ToList();
        }

        ///////////////////////////////////////////////
        //             FoxESS Solar Part
        ///////////////////////////////////////////////
        private async void btnDownloadSolar_Click(object sender, EventArgs e)
        {
            dgvSolar.DataSource = null;
            dgvSolar.Refresh();

            string apiKey = txtbx_foxess_api_key.Text;
            string deviceSn = txtbx_foxess_device_id.Text;
            DateTime date = dtSolarDate.Value;

            string dimension = "day";
            if (rdobtn_monthly.Checked) dimension = "month";
            if (rdobtn_annually.Checked) dimension = "year";

            // Reset overwrite mode BEFORE inserting
            Database.overwriteMode = OverwriteChoice.Ask;

            string raw = await GetFoxEssDailyReportAsync(apiKey, deviceSn, date, dimension);
            var response = JsonConvert.DeserializeObject<FoxResponse>(raw);

            var rows = BuildSolarRows(response, dimension, date);

            if (rows == null) return; //No data available from Fox ESS

            foreach (var row in rows)
            {
                Database.InsertSolarRow(row, dimension);
            }

            //if (dimension == "day")
            //    BuildDailySolarChart(rows);
            //else if (dimension == "month")
            //    BuildMonthlySolarChart(rows);
            //else if (dimension == "year")
            //    BuildYearlySolarChart(rows);


            //// Do after building the chart
            //if (dimension == "day")
            //    ChartUtils.AddSunriseSunsetShading(chartSolar, date,
            //        double.Parse(txtbx_latitude.Text),
            //        double.Parse(txtbx_longitude.Text));

            //ChartUtils.ApplyXAxisLabels(chartSolar, rows, dimension);
            //ChartUtils.SetChartTitle(chartSolar, dimension, date, GetSelectedEnergySource());
        }


        public static string Md5(string input)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(input);
                var hash = md5.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", "").ToLower();
            }
        }

        public static HttpClient BuildFoxEssClient(string apiKey, string path)
        {
            var client = new HttpClient();

            string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

            // Signature = MD5(path + "\r\n" + token + "\r\n" + timestamp)
            string signatureInput = path + "\r\n" + apiKey + "\r\n" + timestamp;
            string signature = Md5(signatureInput);

            client.DefaultRequestHeaders.Add("Token", apiKey);
            client.DefaultRequestHeaders.Add("Timestamp", timestamp);
            client.DefaultRequestHeaders.Add("Signature", signature);
            client.DefaultRequestHeaders.Add("Lang", "en");
            client.DefaultRequestHeaders.Add("Timezone", "Europe/London");

            return client;
        }

        public async Task<string> GetFoxEssDailyReportAsync(string apiKey, string deviceSn, DateTime date, string myDimension)
        {
            string path = "/op/v0/device/report/query";
            string url = "https://www.foxesscloud.com" + path;

            var client = BuildFoxEssClient(apiKey, path);

            var body = new
            {
                sn = deviceSn,
                variables = new[]
                {
                    "feedin",
                    "gridConsumption",
                    "chargeEnergyToTal",
                    "dischargeEnergyToTal",
                    "loads",
                    "PVEnergyTotal"
                },
                dimension = myDimension,
                year = date.Year,
                month = date.Month,
                day = date.Day
            };


            string json = JsonConvert.SerializeObject(body);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await client.PostAsync(url, content);
            string result = await response.Content.ReadAsStringAsync();

            return result;
        }

        public List<SolarRow> BuildSolarRows(FoxResponse response, string dimension, DateTime date)
        {
            if (response == null)
            {
                MsgBox.Show("Check the information sent is correct", "Error", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return null;
            }

            var rows = new List<SolarRow>();

            if (response.result.Count < 1)
            {
                MsgBox.Show("No Data available for " + date.ToShortDateString(), "No Data", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return null;
            }

            int count = response.result[0].values.Length;

            for (int i = 0; i < count; i++)
            {
                var row = new SolarRow();

                // REAL date stored internally
                row.Date = date;

                // PRETTY date for UI
                if (dimension == "day")
                    row.DisplayDate = date.ToString("dd MMM yyyy");
                else if (dimension == "month")
                    row.DisplayDate = date.ToString("MMM yyyy");
                else if (dimension == "year")
                    row.DisplayDate = date.ToString("yyyy");

                // Period label
                if (dimension == "day")
                    row.Period = $"{i:00}:00";
                else if (dimension == "month")
                    row.Period = $"Day {i + 1}";
                else if (dimension == "year")
                    row.Period = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(i + 1);

                // Fill values
                foreach (var item in response.result)
                {
                    decimal value = item.values[i];

                    switch (item.variable)
                    {
                        case "feedin": row.FeedIn = value; break;
                        case "gridConsumption": row.GridConsumption = value; break;
                        case "chargeEnergyToTal": row.ChargeEnergy = value; break;
                        case "dischargeEnergyToTal": row.DischargeEnergy = value; break;
                        case "loads": row.Loads = value; break;
                        case "PVEnergyTotal": row.PVEnergy = value; break;
                    }
                }

                rows.Add(row);
            }
            return rows;
        }


        ////////////////////////////////////////////////////////////////////////////
        /// Solar Charting
        ////////////////////////////////////////////////////////////////////////////

        // Daily Solar Charts - method
        private void BuildDailySolarChart(List<SolarRow> rows)
        {
            double longitude = double.Parse(txtbx_longitude.Text);
            double latitude = double.Parse(txtbx_latitude.Text);
            DateTime date = dtSolarDate.Value;

            ChartUtils.PrepareChart(chartSolar, "day");

            ChartUtils.AddSeries(chartSolar, "Solar", Color.Gold, rows.Select(r => r.PVEnergy).ToList(), date, "day");
            ChartUtils.AddSeries(chartSolar, "Loads", Color.Blue, rows.Select(r => r.Loads).ToList(), date, "day");
            ChartUtils.AddSeries(chartSolar, "Grid Import", Color.Red, rows.Select(r => r.GridConsumption).ToList(), date, "day");
            ChartUtils.AddSeries(chartSolar, "Feed-in", Color.Green, rows.Select(r => r.FeedIn).ToList(), date, "day");

            chartSolar.ChartAreas[0].AxisX.Title = "Time";
            chartSolar.ChartAreas[0].AxisY.Title = "kWh";
        }

        // Weekly Solar Charts - method
        private void BuildMonthlySolarChart(List<SolarRow> rows)
        {
            DateTime date = dtSolarDate.Value;

            ChartUtils.PrepareChart(chartSolar, "month");

            ChartUtils.AddSeries(chartSolar, "Solar", Color.Gold, rows.Select(r => r.PVEnergy).ToList(), date, "month");
            ChartUtils.AddSeries(chartSolar, "Loads", Color.Blue, rows.Select(r => r.Loads).ToList(), date, "month");
            ChartUtils.AddSeries(chartSolar, "Grid Import", Color.Red, rows.Select(r => r.GridConsumption).ToList(), date, "month");
            ChartUtils.AddSeries(chartSolar, "Feed-in", Color.Green, rows.Select(r => r.FeedIn).ToList(), date, "month");

            chartSolar.ChartAreas[0].AxisX.Title = "Day";
            chartSolar.ChartAreas[0].AxisY.Title = "kWh";
        }

        // Annual Solar Charts - method
        private void BuildYearlySolarChart(List<SolarRow> rows)
        {
            DateTime date = dtSolarDate.Value;

            ChartUtils.PrepareChart(chartSolar, "year");

            ChartUtils.AddSeries(chartSolar, "Solar", Color.Gold, rows.Select(r => r.PVEnergy).ToList(), date, "year");
            ChartUtils.AddSeries(chartSolar, "Loads", Color.Blue, rows.Select(r => r.Loads).ToList(), date, "year");
            ChartUtils.AddSeries(chartSolar, "Grid Import", Color.Red, rows.Select(r => r.GridConsumption).ToList(), date, "year");
            ChartUtils.AddSeries(chartSolar, "Feed-in", Color.Green, rows.Select(r => r.FeedIn).ToList(), date, "year");

            chartSolar.ChartAreas[0].AxisX.Title = "Month";
            chartSolar.ChartAreas[0].AxisY.Title = "kWh";
        }


        ////////////////////////////////////////////////////////////////////////////////////
        /// This section gets data out of the database
        /// and draws it to a chart
        ////////////////////////////////////////////////////////////////////////////////////

        private void btnLoadDatabase_Click(object sender, EventArgs e)
        {
            try
            {
                LoadAvailableYears();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to load database:\n" + ex.Message);
            }
        }

        private void btnDrawChart_Click(object sender, EventArgs e)
        {
            try
            {
                string source = GetSelectedEnergySource();

                if (clbYears.CheckedItems.Count == 0)
                {
                    MessageBox.Show("Please select a year.");
                    return;
                }

                int year = (int)clbYears.CheckedItems[0];

                string dimension = GetSelectedChartDimension();

                int month = 1;
                int day = 1;

                // Monthly and daily charts require a month.
                if (dimension == "day" || dimension == "month")
                {
                    if (clbMonths.CheckedItems.Count == 0)
                    {
                        MessageBox.Show("Please select a month.");
                        return;
                    }

                    month = ((MonthItem)
                        clbMonths.CheckedItems[0]).Number;
                }

                // Daily charts also require a day.
                if (dimension == "day")
                {
                    if (clbDays.CheckedItems.Count == 0)
                    {
                        MessageBox.Show("Please select a day.");
                        return;
                    }

                    day = (int)clbDays.CheckedItems[0];
                }

                DateTime date = new DateTime(year, month, day);

                List<HistoryPoint> rows;

                if (source == "Solar")
                {
                    rows = DatabaseHistory.LoadSolarData(
                        date, dimension);
                }
                else
                {
                    rows = DatabaseHistory.LoadOctopusData(
                        source, date, dimension);
                }

                if (rows == null || rows.Count == 0)
                {
                    ChartUtils.PrepareChart(
                        chartDatabaseData, dimension);

                    MessageBox.Show(
                        "No stored " + source +
                        " data is available for " +
                        date.ToString("dd/MM/yyyy") +
                        " (" + dimension + ").",
                        "No Data",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                DrawDatabaseChart(rows, source, dimension, date);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to draw chart:\n\n" +
                    ex.ToString(),
                    "Chart Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private string GetSelectedEnergySource()
        {
            if (rdoElectricity.Checked)
                return "Electricity";

            if (rdoGas.Checked)
                return "Gas";

            if (rdoSolar.Checked)
                return "Solar";

            throw new InvalidOperationException(
                "Please select an energy source.");
        }

        private void LoadAvailableYears()
        {
            updatingDateLists = true;

            try
            {
                clbYears.Items.Clear();
                clbMonths.Items.Clear();
                clbDays.Items.Clear();

                string source = GetSelectedEnergySource();

                string dimension = GetSelectedChartDimension();

                var years = DatabaseHistory.GetAvailableYears(
                    source, dimension);

                foreach (int year in years)
                {
                    clbYears.Items.Add(year);
                }

                UpdateDateSelectionControls(dimension);
            }
            finally
            {
                updatingDateLists = false;
            }
        }

        private void clbYears_ItemCheck(
            object sender, ItemCheckEventArgs e)
        {
            BeginInvoke(new Action(() =>
            {
                if (updatingDateLists)
                    return;

                updatingDateLists = true;

                try
                {
                    // Allow only one year to be checked.
                    if (e.NewValue == CheckState.Checked)
                    {
                        for (int i = 0; i < clbYears.Items.Count; i++)
                        {
                            if (i != e.Index)
                                clbYears.SetItemChecked(i, false);
                        }
                    }

                    clbMonths.Items.Clear();
                    clbDays.Items.Clear();

                    if (clbYears.CheckedItems.Count == 0)
                        return;

                    int year = (int)clbYears.CheckedItems[0];

                    string source = GetSelectedEnergySource();

                    string dimension = GetSelectedChartDimension();

                    if (dimension == "year")
                        return;

                    var months = DatabaseHistory.GetAvailableMonths(
                        source,
                        dimension,
                        year);

                    foreach (int month in months)
                    {
                        clbMonths.Items.Add(new MonthItem(month));
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
                finally
                {
                    updatingDateLists = false;
                }
            }));
        }

        private void clbMonths_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            BeginInvoke(new Action(() =>
             {
                 if (updatingDateLists)
                     return;

                 updatingDateLists = true;

                 try
                 {
                     if (e.NewValue == CheckState.Checked)
                     {
                         for (int i = 0; i < clbMonths.Items.Count; i++)
                         {
                             if (i != e.Index)
                                 clbMonths.SetItemChecked(i, false);
                         }
                     }

                     clbDays.Items.Clear();

                     if (clbYears.CheckedItems.Count == 0 ||
                         clbMonths.CheckedItems.Count == 0)
                         return;

                     int year = (int)clbYears.CheckedItems[0];

                     int month =
                         ((MonthItem)clbMonths.CheckedItems[0]).Number;

                     string source = GetSelectedEnergySource();

                     string dimension = GetSelectedChartDimension();

                     if (dimension != "day")
                         return;

                     var days = DatabaseHistory.GetAvailableDays(
                         source,
                         dimension,
                         year,
                         month);

                     foreach (int day in days)
                     {
                         clbDays.Items.Add(day);
                     }
                 }
                 catch (Exception ex)
                 {
                     MessageBox.Show(ex.Message);
                 }
                 finally
                 {
                     updatingDateLists = false;
                 }
             }));
        }

        private void clbDays_ItemCheck(
            object sender, ItemCheckEventArgs e)
        {
            if (updatingDateLists)
                return;

            BeginInvoke(new Action(() =>
            {
                updatingDateLists = true;

                try
                {
                    if (e.NewValue == CheckState.Checked)
                    {
                        for (int i = 0; i < clbDays.Items.Count; i++)
                        {
                            if (i != e.Index)
                                clbDays.SetItemChecked(i, false);
                        }
                    }
                }
                finally
                {
                    updatingDateLists = false;
                }
            }));
        }

        private void EnergySource_CheckedChanged(
            object sender, EventArgs e)
        {
            RadioButton radio = sender as RadioButton;

            if (radio != null && radio.Checked)
            {
                LoadAvailableYears();
            }
        }

        private void ChartDimension_CheckedChanged(object sender, EventArgs e)
        {
            RadioButton radio = sender as RadioButton;

            if (radio != null && radio.Checked)
            {
                LoadAvailableYears();
            }
        }

        private void DrawDatabaseChart(
    List<HistoryPoint> rows,
    string source,
    string dimension,
    DateTime date)
        {
            ChartUtils.PrepareChart(chartDatabaseData, dimension);

            var area = chartDatabaseData.ChartAreas[0];

            area.AxisY.Title = "Energy (kWh)";

            if (dimension == "day")
            {
                double latitude;
                double longitude;

                if (TryGetCoordinates(out latitude, out longitude))
                {
                    ChartUtils.AddSunriseSunsetShading(
                        chartDatabaseData,
                        date,
                        latitude,
                        longitude);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine(
                        "Sunrise/sunset shading skipped: " +
                        "invalid latitude or longitude.");
                }
            }
            else
            {
                area.AxisX.Title =
                    dimension == "month" ? "Day" : "Month";

                area.AxisX.IntervalType = DateTimeIntervalType.Number;
                area.AxisX.Interval = 1;

                area.AxisX.Minimum = 0.5;

                area.AxisX.Maximum = dimension == "month"
                    ? DateTime.DaysInMonth(date.Year, date.Month) + 0.5
                    : 12.5;

                area.AxisX.IsMarginVisible = false;
            }

            if (source == "Electricity")
            {
                AddDatabaseSeries(
                    "Import", Color.Red,
                    rows, r => r.Import, dimension, SeriesChartType.Column);

                AddDatabaseSeries(
                    "Export", Color.Green,
                    rows, r => r.Export, dimension, SeriesChartType.Column);
            }
            else if (source == "Gas")
            {
                AddDatabaseSeries(
                    "Gas", Color.Orange,
                    rows, r => r.Gas, dimension, SeriesChartType.Column);
            }
            else if (source == "Solar")
            {
                AddDatabaseSeries(
                    "Solar", Color.Orange,
                    rows, r => r.Solar, dimension, SeriesChartType.Column);

                AddDatabaseSeries(
                    "Loads", Color.Blue,
                    rows, r => r.Loads, dimension, SeriesChartType.Column);

                AddDatabaseSeries(
                    "Grid Import", Color.Red,
                    rows, r => r.GridImport, dimension, SeriesChartType.Column);

                AddDatabaseSeries(
                    "Feed-in", Color.Green,
                    rows, r => r.FeedIn, dimension, SeriesChartType.Column);
            }

            if (dimension == "day")
            {
                double latitude;
                double longitude;

                if (TryGetCoordinates(out latitude, out longitude))
                {
                    ChartUtils.AddSunriseSunsetShading(
                        chartDatabaseData,
                        date,
                        latitude,
                        longitude);
                }
                else
                {
                    MessageBox.Show(
                        "Unable to calculate sunrise and sunset.\n\n" +
                        "Latitude: " + txtbx_latitude.Text + "\n" +
                        "Longitude: " + txtbx_longitude.Text,
                        "Invalid Coordinates",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }

            string ChartType = "Solar";
            if (rdoElectricity.Checked) ChartType = "Electricity";
            if (rdoGas.Checked) ChartType = "Gas";

            ChartUtils.SetChartTitle(chartDatabaseData, dimension, date, ChartType);

            ApplyDatabaseChartLabels(dimension, date);
        }

        private void AddDatabaseSeries(
            string name,
            Color color,
            List<HistoryPoint> rows,
            Func<HistoryPoint, decimal?> valueSelector,
            string dimension,
            SeriesChartType mySeriesChartType)
        {


            var series = new Series(name)
            {
                ChartType = mySeriesChartType,
                Color = color,
                BorderWidth = 2,
                XValueType = dimension == "day"
                     ? ChartValueType.DateTime
                     : ChartValueType.Double,
                IsXValueIndexed = false
            };

            foreach (var row in rows)
            {
                decimal? value = valueSelector(row);

                double x;

                if (dimension == "day")
                    x = row.Date.ToOADate();
                else if (dimension == "month")
                    x = row.Date.Day;
                else
                    x = row.Date.Month;

                int index = series.Points.AddXY(
                    x, (double)(value ?? 0m));

                var point = series.Points[index];

                if (!value.HasValue)
                {
                    point.IsEmpty = true;
                    continue;
                }

                string label;

                if (dimension == "day")
                    label = row.Date.ToString("dd/MM/yyyy HH:mm");
                else if (dimension == "month")
                    label = row.Date.ToString("dd/MM/yyyy");
                else
                    label = row.Date.ToString("MMMM yyyy");

                point.ToolTip =
                    $"{name}\n{label}\n{value.Value:0.###} kWh";
            }

            chartDatabaseData.Series.Add(series);
        }

        private void ApplyDatabaseChartLabels(
            string dimension,
            DateTime date)
        {
            var axis = chartDatabaseData.ChartAreas[0].AxisX;

            axis.CustomLabels.Clear();

            if (dimension == "day")
                return;

            if (dimension == "month")
            {
                int days = DateTime.DaysInMonth(
                    date.Year, date.Month);

                for (int i = 1; i <= days; i++)
                {
                    axis.CustomLabels.Add(
                        i - 0.5,
                        i + 0.5,
                        i.ToString());
                }
            }
            else if (dimension == "year")
            {
                for (int i = 1; i <= 12; i++)
                {
                    string monthName =
                        System.Globalization.CultureInfo
                            .CurrentCulture.DateTimeFormat
                            .GetAbbreviatedMonthName(i);

                    axis.CustomLabels.Add(
                        i - 0.5,
                        i + 0.5,
                        monthName);
                }
            }
        }

        // ----------------------------------------------------------------
        // Check For Missing Readings
        // ----------------------------------------------------------------
        private string BuildMissingReadingsUrl(
            string meterType,
            string meterPoint,
            string serial,
            DateTime fromUtc,
            DateTime toUtc)
        {
            string endpoint;

            if (meterType == "electricity")
            {
                endpoint =
                    "electricity-meter-points/" +
                    Uri.EscapeDataString(meterPoint);
            }
            else if (meterType == "gas")
            {
                endpoint =
                    "gas-meter-points/" +
                    Uri.EscapeDataString(meterPoint);
            }
            else
            {
                throw new ArgumentException("Invalid meter type.");
            }

            // Treat the end of the range as exclusive.
            DateTime apiEnd = toUtc.AddSeconds(-1);

            return
                "https://api.octopus.energy/v1/" +
                endpoint +
                "/meters/" + Uri.EscapeDataString(serial) +
                "/consumption/" +
                "?period_from=" + Uri.EscapeDataString(
                    fromUtc.ToString("yyyy-MM-ddTHH:mm:ssZ")) +
                "&period_to=" + Uri.EscapeDataString(
                    apiEnd.ToString("yyyy-MM-ddTHH:mm:ssZ")) +
                "&page_size=1000&order_by=period";
        }

        private DateTime ConvertUkTimeToUtc(DateTime localDate)
        {
            TimeZoneInfo uk =
                TimeZoneInfo.FindSystemTimeZoneById(
                    "GMT Standard Time");

            DateTime unspecified = DateTime.SpecifyKind(
                localDate, DateTimeKind.Unspecified);

            if (uk.IsInvalidTime(unspecified) ||
                uk.IsAmbiguousTime(unspecified))
            {
                throw new ArgumentException(
                    "The selected time is ambiguous or invalid " +
                    "because of a clock change.");
            }

            return TimeZoneInfo.ConvertTimeToUtc(
                unspecified, uk);
        }

        private async void btnDownloadMissing_Click(object sender, EventArgs e)
        {
            btnDownloadMissing.Enabled = false;

            try
            {
                DateTime from = BuildDateTime(
                    dtPicker_date_from,
                    cmbobx_hour_from,
                    cmbobx_minute_from);

                DateTime to = BuildDateTime(
                    dtPicker_date_to,
                    cmbobx_hour_to,
                    cmbobx_minute_to);

                DateTime fromUtc = ConvertUkTimeToUtc(from);
                DateTime toUtc = ConvertUkTimeToUtc(to);

                if (toUtc <= fromUtc)
                {
                    MessageBox.Show(
                        "The end date must be after the start date.");
                    return;
                }

                TimeSpan halfHour = TimeSpan.FromMinutes(30);

                if (fromUtc.Ticks % halfHour.Ticks != 0 ||
                    toUtc.Ticks % halfHour.Ticks != 0)
                {
                    MessageBox.Show(
                        "Please select half-hour boundaries.");
                    return;
                }

                // Only include intervals that have fully completed.
                DateTime nowUtc = DateTime.UtcNow;

                long completedTicks =
                    nowUtc.Ticks / halfHour.Ticks * halfHour.Ticks;

                DateTime completedUntil =
                    new DateTime(completedTicks, DateTimeKind.Utc);

                if (toUtc > completedUntil)
                    toUtc = completedUntil;

                if (toUtc <= fromUtc)
                {
                    MessageBox.Show(
                        "No completed half-hour intervals exist " +
                        "in the selected date range.");
                    return;
                }

                // Load the database once before recovery.
                var snapshotBefore =
                    MissingReadingFinder.LoadSnapshot(fromUtc, toUtc);

                // Find missing electricity import readings.
                var importBefore = MissingReadingFinder.FindMissing(
                    snapshotBefore,
                    MissingReadingFinder.ReadingType.ElectricityImport,
                    fromUtc,
                    toUtc);

                // Find missing electricity export readings.
                var exportBefore = MissingReadingFinder.FindMissing(
                    snapshotBefore,
                    MissingReadingFinder.ReadingType.ElectricityExport,
                    fromUtc,
                    toUtc);

                // Find missing gas readings.
                var gasBefore = MissingReadingFinder.FindMissing(
                    snapshotBefore,
                    MissingReadingFinder.ReadingType.Gas,
                    fromUtc,
                    toUtc);

                // Calculate missing totals.
                int countImport = importBefore.Sum(p => p.MissingCount);
                int countExport = exportBefore.Sum(p => p.MissingCount);
                int countGas = gasBefore.Sum(p => p.MissingCount);

                DialogResult answer = MessageBox.Show(
                    "Missing readings detected:\n\n" +
                    "Electricity Import: " + countImport + "\n" +
                    "Electricity Export: " + countExport + "\n" +
                    "Gas: " + countGas + "\n\n" +
                    "Download available missing readings?",
                    "Missing Readings",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes)
                    return;

                int savedImport = 0;
                int savedExport = 0;
                int savedGas = 0;

                using (var client =
                    new OctopusClient(txtbx_api_key.Text.Trim()))
                {
                    savedImport = await RecoverMissingAsync(
                        client,
                        MissingReadingFinder.ReadingType.ElectricityImport,
                        importBefore,
                        txtbx_electric_import_mpan.Text.Trim(),
                        txtbx_electric_serial_num.Text.Trim());

                    savedExport = await RecoverMissingAsync(
                        client,
                        MissingReadingFinder.ReadingType.ElectricityExport,
                        exportBefore,
                        txtbx_electric_export_mpan.Text.Trim(),
                        txtbx_electric_serial_num.Text.Trim());

                    savedGas = await RecoverMissingAsync(
                        client,
                        MissingReadingFinder.ReadingType.Gas,
                        gasBefore,
                        txtbx_gas_mprn.Text.Trim(),
                        txtbx_gas_serial_num.Text.Trim());
                }

                // Reload the database after recovery.
                var snapshotAfter =
                    MissingReadingFinder.LoadSnapshot(fromUtc, toUtc);

                // Check remaining electricity import gaps.
                int remainingImport =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.ElectricityImport,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                // Check remaining electricity export gaps.
                int remainingExport =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.ElectricityExport,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                // Check remaining gas gaps.
                int remainingGas =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.Gas,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                int recoveredImport = countImport - remainingImport;
                int recoveredExport = countExport - remainingExport;
                int recoveredGas = countGas - remainingGas;

                MessageBox.Show(
                    "Missing Reading Recovery Results\n\n" +

                    "Electricity Import\n" +
                    $"Recovered: {recoveredImport}\n" +
                    $"Still Missing: {remainingImport}\n\n" +

                    "Electricity Export\n" +
                    $"Recovered: {recoveredExport}\n" +
                    $"Still Missing: {remainingExport}\n\n" +

                    "Gas\n" +
                    $"Recovered: {recoveredGas}\n" +
                    $"Still Missing: {remainingGas}",

                    "Recovery Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to complete missing reading recovery:\n\n" +
                    ex.ToString(),
                    "Recovery Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                btnDownloadMissing.Enabled = true;
            }
        }

        private async Task<int> RecoverMissingAsync(
            OctopusClient client,
            MissingReadingFinder.ReadingType type,
            List<MissingPeriod> missing,
            string meterPoint,
            string serial)
        {
            if (missing == null || missing.Count == 0)
                return 0;

            return await MissingReadingDownloader.DownloadAsync(
                client,
                type,
                missing,
                meterPoint,
                serial);
        }

        private void btnGenerateReport_Click(
            object sender, EventArgs e)
        {
            try
            {
                DateTime from = BuildDateTime(
                    dtPicker_date_from,
                    cmbobx_hour_from,
                    cmbobx_minute_from);

                DateTime to = BuildDateTime(
                    dtPicker_date_to,
                    cmbobx_hour_to,
                    cmbobx_minute_to);

                DateTime fromUtc = ConvertUkTimeToUtc(from);
                DateTime toUtc = ConvertUkTimeToUtc(to);

                if (toUtc <= fromUtc)
                {
                    MessageBox.Show(
                        "Please select a valid date range.");
                    return;
                }

                // Only report completed half-hour intervals.
                TimeSpan halfHour = TimeSpan.FromMinutes(30);

                long completedTicks =
                    DateTime.UtcNow.Ticks / halfHour.Ticks
                    * halfHour.Ticks;

                DateTime completedUntil =
                    new DateTime(completedTicks, DateTimeKind.Utc);

                if (toUtc > completedUntil)
                    toUtc = completedUntil;

                if (toUtc <= fromUtc)
                {
                    MessageBox.Show(
                        "No completed intervals exist in this range.");
                    return;
                }

                if (fromUtc.Ticks % halfHour.Ticks != 0 ||
                    toUtc.Ticks % halfHour.Ticks != 0)
                {
                    MessageBox.Show(
                        "Please select half-hour boundaries.");
                    return;
                }

                var report = CompletenessReport.Generate(
                    fromUtc, toUtc);

                dgvMissingReadings.DataSource = null;
                dgvMissingReadings.DataSource = report;

                FormatCompletenessGrid();

                int completeDays =
                    report.Count(r => r.Status == "Complete");

                int incompleteDays =
                    report.Count(r => r.Status == "Incomplete");

                int noDataDays =
                    report.Count(r => r.Status == "No Data");

                int missingImport =
                    report.Sum(r => r.ImportMissing);

                int missingExport =
                    report.Sum(r => r.ExportMissing);

                int missingGas =
                    report.Sum(r => r.GasMissing);

                lblReportSummary.Text =
                    $"Days checked: {report.Count}    " +
                    $"Complete: {completeDays}    " +
                    $"Incomplete: {incompleteDays}    " +
                    $"No Data: {noDataDays}\n" +
                    $"Missing readings - " +
                    $"Import: {missingImport}    " +
                    $"Export: {missingExport}    " +
                    $"Gas: {missingGas}";

            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to generate completeness report:\n\n" +
                    ex.ToString());
            }
        }

        private void FormatCompletenessGrid()
        {
            dgvMissingReadings.MultiSelect = false;

            dgvMissingReadings.SelectionMode =
                DataGridViewSelectionMode.FullRowSelect;

            dgvMissingReadings.AutoSizeColumnsMode =
                DataGridViewAutoSizeColumnsMode.Fill;

            dgvMissingReadings.ReadOnly = true;

            dgvMissingReadings.AllowUserToAddRows = false;

            dgvMissingReadings.SelectionMode =
                DataGridViewSelectionMode.FullRowSelect;

            if (dgvMissingReadings.Columns["Date"] != null)
            {
                dgvMissingReadings.Columns["Date"]
                    .DefaultCellStyle.Format = "dd/MM/yyyy";
            }

            foreach (DataGridViewRow row in dgvMissingReadings.Rows)
            {
                if (row.IsNewRow)
                    continue;
                string[] solarColumns =
                {
                    "SolarDaily",
                    "SolarMonthly",
                    "SolarAnnual"
                };

                foreach (string column in solarColumns)
                {
                    if (dgvMissingReadings.Columns[column] == null)
                        continue;

                    string value =
                        Convert.ToString(row.Cells[column].Value);

                    row.Cells[column].Style.BackColor =
                        value == "Available"
                            ? Color.LightGreen
                            : Color.LightCoral;
                }

                var item = row.DataBoundItem as CompletenessReportRow;

                if (item == null)
                    continue;

                switch (item.Status)
                {
                    case "Complete":
                        row.DefaultCellStyle.BackColor =
                            Color.LightGreen;
                        break;

                    case "Incomplete":
                        row.DefaultCellStyle.BackColor =
                            Color.LightYellow;
                        break;

                    case "No Data":
                        row.DefaultCellStyle.BackColor =
                            Color.LightCoral;
                        break;
                }
            }

            dgvMissingReadings.ClearSelection();
        }

        private void GetUkDayUtcRange(DateTime date, out DateTime fromUtc, out DateTime toUtc)
        {
            TimeZoneInfo uk =
                TimeZoneInfo.FindSystemTimeZoneById(
                    "GMT Standard Time");

            DateTime start = DateTime.SpecifyKind(
                date.Date, DateTimeKind.Unspecified);

            DateTime end = DateTime.SpecifyKind(
                date.Date.AddDays(1), DateTimeKind.Unspecified);

            fromUtc = TimeZoneInfo.ConvertTimeToUtc(start, uk);
            toUtc = TimeZoneInfo.ConvertTimeToUtc(end, uk);
        }

        private async void btnRecoverSelectedDay_Click(object sender, EventArgs e)
        {
            btnRecoverSelectedDay.Enabled = false;
            dgvRecoverySummary.DataSource = null;

            lblRecoveryTitle.Text = "Recovery Results";

            try
            {
                if (dgvMissingReadings.CurrentRow == null)
                {
                    MessageBox.Show(
                        "Please select a day from the report.");
                    return;
                }

                var selected =
                    dgvMissingReadings.CurrentRow.DataBoundItem
                        as CompletenessReportRow;

                if (selected == null)
                {
                    MessageBox.Show(
                        "Please select a valid report row.");
                    return;
                }

                if (selected.TotalMissing == 0)
                {
                    MessageBox.Show(
                        "This day has no missing readings.");
                    return;
                }

                DateTime fromUtc;
                DateTime toUtc;

                GetUkDayUtcRange(
                    selected.Date,
                    out fromUtc,
                    out toUtc);

                // Do not request future readings.
                TimeSpan halfHour = TimeSpan.FromMinutes(30);

                long completedTicks =
                    DateTime.UtcNow.Ticks / halfHour.Ticks
                    * halfHour.Ticks;

                DateTime completedUntil =
                    new DateTime(
                        completedTicks, DateTimeKind.Utc);

                if (toUtc > completedUntil)
                    toUtc = completedUntil;

                if (toUtc <= fromUtc)
                {
                    MessageBox.Show(
                        "No completed readings are available yet.");
                    return;
                }

                var snapshot =
                    MissingReadingFinder.LoadSnapshot(
                        fromUtc, toUtc);

                var importMissing =
                    MissingReadingFinder.FindMissing(
                        snapshot,
                        MissingReadingFinder.ReadingType.ElectricityImport,
                        fromUtc, toUtc);

                var exportMissing =
                    MissingReadingFinder.FindMissing(
                        snapshot,
                        MissingReadingFinder.ReadingType.ElectricityExport,
                        fromUtc, toUtc);

                var gasMissing =
                    MissingReadingFinder.FindMissing(
                        snapshot,
                        MissingReadingFinder.ReadingType.Gas,
                        fromUtc, toUtc);

                int importCount =
                    importMissing.Sum(p => p.MissingCount);

                int exportCount =
                    exportMissing.Sum(p => p.MissingCount);

                int gasCount =
                    gasMissing.Sum(p => p.MissingCount);

                DialogResult answer = MessageBox.Show(
                    $"Recover missing readings for " +
                    $"{selected.Date:dd/MM/yyyy}?\n\n" +
                    $"Electricity Import: {importCount}\n" +
                    $"Electricity Export: {exportCount}\n" +
                    $"Gas: {gasCount}",
                    "Recover Selected Day",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes)
                    return;

                int savedImport;
                int savedExport;
                int savedGas;

                using (var client = new OctopusClient(txtbx_api_key.Text.Trim()))
                {
                    savedImport =
                        await MissingReadingDownloader.DownloadAsync(
                            client,
                            MissingReadingFinder.ReadingType.ElectricityImport,
                            importMissing,
                            txtbx_electric_import_mpan.Text.Trim(),
                            txtbx_electric_serial_num.Text.Trim());

                    savedExport =
                        await MissingReadingDownloader.DownloadAsync(
                            client,
                            MissingReadingFinder.ReadingType.ElectricityExport,
                            exportMissing,
                            txtbx_electric_export_mpan.Text.Trim(),
                            txtbx_electric_serial_num.Text.Trim());

                    savedGas =
                        await MissingReadingDownloader.DownloadAsync(
                            client,
                            MissingReadingFinder.ReadingType.Gas,
                            gasMissing,
                            txtbx_gas_mprn.Text.Trim(),
                            txtbx_gas_serial_num.Text.Trim());
                }

               // Reload the database after recovery.
                var snapshotAfter =
                    MissingReadingFinder.LoadSnapshot(
                        fromUtc, toUtc);

                // Count remaining electricity import gaps.
                int remainingImport =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.ElectricityImport,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                // Count remaining electricity export gaps.
                int remainingExport =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.ElectricityExport,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                // Count remaining gas gaps.
                int remainingGas =
                    MissingReadingFinder.FindMissing(
                            snapshotAfter,
                            MissingReadingFinder.ReadingType.Gas,
                            fromUtc,
                            toUtc)
                        .Sum(p => p.MissingCount);

                DisplayRecoverySummary(
                    selected.Date,
                    importCount,
                    exportCount,
                    gasCount,
                    remainingImport,
                    remainingExport,
                    remainingGas);

                // Refresh the completeness report.
                btnGenerateReport_Click(btnGenerateReport, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to recover selected day:\n\n" +
                    ex.ToString(),
                    "Recovery Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                btnRecoverSelectedDay.Enabled = true;
            }
        }

        private void DisplayRecoverySummary(
            DateTime date,
            int importBefore,
            int exportBefore,
            int gasBefore,
            int importRemaining,
            int exportRemaining,
            int gasRemaining)
        {
            var rows = new List<RecoverySummaryRow>
            {
                new RecoverySummaryRow
                {
                    EnergyType = "Electricity Import",
                    MissingBefore = importBefore,
                    Recovered = importBefore - importRemaining,
                    StillMissing = importRemaining
                },

                new RecoverySummaryRow
                {
                    EnergyType = "Electricity Export",
                    MissingBefore = exportBefore,
                    Recovered = exportBefore - exportRemaining,
                    StillMissing = exportRemaining
                },

                new RecoverySummaryRow
                {
                    EnergyType = "Gas",
                    MissingBefore = gasBefore,
                    Recovered = gasBefore - gasRemaining,
                    StillMissing = gasRemaining
                }
            };

            rows.Add(new RecoverySummaryRow
            {
                EnergyType = "TOTAL",
                MissingBefore = rows.Sum(r => r.MissingBefore),
                Recovered = rows.Sum(r => r.Recovered),
                StillMissing = rows.Sum(r => r.StillMissing)
            });

            dgvRecoverySummary.DataSource = null;
            dgvRecoverySummary.DataSource = rows;

            lblRecoveryTitle.Text =
                $"Recovery Results: {date:dd/MM/yyyy}";

            FormatRecoverySummary();
        }

        private void FormatRecoverySummary()
        {
            dgvRecoverySummary.ReadOnly = true;

            dgvRecoverySummary.AllowUserToAddRows = false;

            dgvRecoverySummary.AllowUserToDeleteRows = false;

            dgvRecoverySummary.AllowUserToResizeRows = false;

            dgvRecoverySummary.RowHeadersVisible = false;

            dgvRecoverySummary.MultiSelect = false;

            dgvRecoverySummary.SelectionMode =
                DataGridViewSelectionMode.FullRowSelect;

            dgvRecoverySummary.AutoSizeColumnsMode =
                DataGridViewAutoSizeColumnsMode.Fill;

            foreach (DataGridViewRow row in dgvRecoverySummary.Rows)
            {
                if (row.IsNewRow)
                    continue;

                var item = row.DataBoundItem as RecoverySummaryRow;

                if (item == null)
                    continue;

                if (item.EnergyType == "TOTAL")
                {
                    row.DefaultCellStyle.BackColor =
                        Color.LightSteelBlue;

                    row.DefaultCellStyle.Font =
                        new Font(
                            dgvRecoverySummary.Font,
                            FontStyle.Bold);

                    continue;
                }

                if (item.StillMissing == 0)
                {
                    row.DefaultCellStyle.BackColor =
                        Color.LightGreen;
                }
                else if (item.Recovered > 0)
                {
                    row.DefaultCellStyle.BackColor =
                        Color.LightYellow;
                }
                else
                {
                    row.DefaultCellStyle.BackColor =
                        Color.LightCoral;
                }
            }

            dgvRecoverySummary.ClearSelection();
        }

        // helper to determine the selected chart type
        private string GetSelectedChartDimension()
        {
            if (rdoChartDaily.Checked)
                return "day";

            if (rdoChartMonthly.Checked)
                return "month";

            if (rdoChartYearly.Checked)
                return "year";

            return "day";
        }

        private void UpdateDateSelectionControls(
            string dimension)
        {
            clbYears.Enabled = true;

            clbMonths.Enabled =
                dimension == "day" ||
                dimension == "month";

            clbDays.Enabled =
                dimension == "day";
        }


    }
}
