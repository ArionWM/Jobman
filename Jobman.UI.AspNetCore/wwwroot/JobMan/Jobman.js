
const colorPalette1 = ['#FBF8CC', '#A3C4F3', '#FDE4CF', '#90DBF4', '#FFCFD2', '#8EECF5', '#F1C0E8', '#98F5E1', '#CFBAF0', '#B9FBC0'];
const colorPalette2 = ['#EDDCD2', '#DBE7E4', '#FFF1E6', '#F0EFEB', '#FDE2E4', '#D6E2E9', '#FAD2E1', '#BCD4E6', '#C5DEDD', '#99C1DE'];
const colorPalette3 = ['#0077ae', '#5878c3', '#9773c9', '#d06abc', '#fb639e', '#ff6a75', '#ff8447', '#ffa600', '#7eb0d5', '#91b5e0', '#a6b9ea', '#bdbdf0', '#d4c1f4', '#eac4f6', '#ffc8f5', '#ffbee4', '#ffb5cd', '#ffafb2', '#ffad94', '#ffaf76', '#ffb55a']
const colorPalette4 = ['#398f85', '#53a28a', '#70b48e', '#90c692', '#b3d795', '#d8e69b', '#fff5a5', '#ffdc8d', '#ffc27c', '#fca871', '#f68d6c', '#ec736d', '#de5a71'];
const colorPalette5 = ['#F5B7B1', '#D2B4DE', '#AED6F1', '#A2D9CE', '#F9E79F', '#F5CBA7', '#D5DBDB', '#D5DBDB', '#398f85', '#b3d795', '#ffdc8d', '#f68d6c'];

//https://stackoverflow.com/questions/5560248/programmatically-lighten-or-darken-a-hex-color-or-rgb-and-blend-colors
const pSBC = (p, c0, c1, l) => {
    let r, g, b, P, f, t, h, i = parseInt, m = Math.round, a = typeof (c1) == "string";
    if (typeof (p) != "number" || p < -1 || p > 1 || typeof (c0) != "string" || (c0[0] != 'r' && c0[0] != '#') || (c1 && !a)) return null;
    if (!this.pSBCr) this.pSBCr = (d) => {
        let n = d.length, x = {};
        if (n > 9) {
            [r, g, b, a] = d = d.split(","), n = d.length;
            if (n < 3 || n > 4) return null;
            x.r = i(r[3] == "a" ? r.slice(5) : r.slice(4)), x.g = i(g), x.b = i(b), x.a = a ? parseFloat(a) : -1
        } else {
            if (n == 8 || n == 6 || n < 4) return null;
            if (n < 6) d = "#" + d[1] + d[1] + d[2] + d[2] + d[3] + d[3] + (n > 4 ? d[4] + d[4] : "");
            d = i(d.slice(1), 16);
            if (n == 9 || n == 5) x.r = d >> 24 & 255, x.g = d >> 16 & 255, x.b = d >> 8 & 255, x.a = m((d & 255) / 0.255) / 1000;
            else x.r = d >> 16, x.g = d >> 8 & 255, x.b = d & 255, x.a = -1
        } return x
    };
    h = c0.length > 9, h = a ? c1.length > 9 ? true : c1 == "c" ? !h : false : h, f = this.pSBCr(c0), P = p < 0, t = c1 && c1 != "c" ? this.pSBCr(c1) : P ? { r: 0, g: 0, b: 0, a: -1 } : { r: 255, g: 255, b: 255, a: -1 }, p = P ? p * -1 : p, P = 1 - p;
    if (!f || !t) return null;
    if (l) r = m(P * f.r + p * t.r), g = m(P * f.g + p * t.g), b = m(P * f.b + p * t.b);
    else r = m((P * f.r ** 2 + p * t.r ** 2) ** 0.5), g = m((P * f.g ** 2 + p * t.g ** 2) ** 0.5), b = m((P * f.b ** 2 + p * t.b ** 2) ** 0.5);
    a = f.a, t = t.a, f = a >= 0 || t >= 0, a = f ? a < 0 ? t : t < 0 ? a : a * P + t * p : 0;
    if (h) return "rgb" + (f ? "a(" : "(") + r + "," + g + "," + b + (f ? "," + m(a * 1000) / 1000 : "") + ")";
    else return "#" + (4294967296 + r * 16777216 + g * 65536 + b * 256 + (f ? m(a * 255) : 0)).toString(16).slice(1, f ? undefined : -2)
}

class JobmanHeader {

    dataUrl = '/jobman/metrics/dashboard';
    startUrl = '/jobman/home/start';
    stopUrl = '/jobman/home/stop';
    intervalHandle = null;

    constructor() {
        this.init();
    }

    init() {
        var _this = this;
        $('#btnServerStart').on('click', function () {
            _this.startServer();
        });
        $('#btnServerStop').on('click', function () {
            _this.stopServer();
        });
        this.update();
        this.intervalHandle = setInterval(
            function () {
                _this.update();
            },
            2000);
    }

    update() {
        var _this = this;
        fetch(this.dataUrl)
            .then(function (response) {
                if (!response.ok)
                    throw new Error(response.status);
                return response.json();
            })
            .then(function (result) {
                $('#dispServerName').text(result.name || '-');
                $('#dispServerStatus').text(result.status || '-');
                _this.updateCommandButtons(result.status);
            })
            .catch(function (error) {
                console.log(error);
            });
    }

    updateCommandButtons(status) {
        var waitingStop = status === 'WaitingStop';
        var active = status === 'Active';
        $('#btnServerStart').prop('disabled', waitingStop || active);
        $('#btnServerStop').prop('disabled', waitingStop || !active);
    }

    async startServer() {
        if (!window.confirm('Start Jobman server?'))
            return;
        await this.sendCommand(this.startUrl);
    }

    async stopServer() {
        if (!window.confirm('Stop Jobman server?'))
            return;
        await this.sendCommand(this.stopUrl);
    }

    async sendCommand(url) {
        try {
            var response = await fetch(url, { method: 'POST' });
            if (!response.ok && response.status !== 409)
                console.log(response.status);
            this.update();
            if (window.dashboardServerDataProvider)
                window.dashboardServerDataProvider.update();
        }
        catch (error) {
            console.log(error);
        }
    }
}

class DashboardServerDataProvider {

    dataUrl = '/jobman/metrics/dashboard';
    intervalHandle = null;

    constructor() {
        this.init();
    }


    init() {
        var _this = this;
        $('#poolTableBody').on('click', 'tr[data-pool]', function (event) {
            var poolName = $(this).attr('data-pool');
            if (!poolName)
                return;
            if ($(event.target).closest('a').length)
                return;
            window.open('/jobman/jobs?pool=' + encodeURIComponent(poolName), '_blank');
        });
        this.update();
        this.intervalHandle = setInterval(
            function () {
                _this.update();
            },
            1000);
    }

    update() {

        var _this = this;
        $.ajax(
            {
                url: this.dataUrl,
                type: 'GET',
                traditional: true,
                success: function (result) {
                    _this.dataReceived(result);
                },
                error: function (xhr, status, error) {
                    console.log(xhr);
                    console.log(status);
                    console.log(error);

                    //alert(error);
                }
            }
        );
    }

    dataReceived(result) {
        console.log(result);
        $('#dispServerName').text(result.name || '-');
        $('#dispServerStatus').text(result.status || '-');
        this.updateCommandButtons(result.status);

        $('#dispServerCount').html(1);
        $('#dispPoolCount').html(result.poolCount.toLocaleString());
        $('#dispWorkerCount').html(result.workerCount.toLocaleString());

        $('#dispWaitingJobCount').html(result.workDataGlobal.waiting.toLocaleString());
        $('#inBufferJobCount').html(result.workDataGlobal.inQueue.toLocaleString());

        $('#dispCompletedJobCount').html(result.workDataGlobal.processed.toLocaleString());
        $('#dispFailedJobCount').html(result.workDataGlobal.fail.toLocaleString());

        this.renderPools(result.pools || []);

        var chartData = result.workDataPoolsUi;
        var chartElement = $('#workGraphChart');
        var workGraphPlugin = WorkGraph.getInstance(chartElement);
        workGraphPlugin.update(chartData);
    }

    renderPools(pools) {
        var rows = [];
        for (var i = 0; i < pools.length; i++) {
            var pool = pools[i];
            var lastError = pool.lastError ? $('<div>').text(pool.lastError).html() : '';
            var poolName = pool.name || '';
            rows.push(
                '<tr data-pool="' + $('<div>').text(poolName).html() + '" class="jobman-pool-row">' +
                '<td><a class="jobman-pool-link" href="/jobman/jobs?pool=' + encodeURIComponent(poolName) + '" target="_blank" rel="noopener">' + $('<div>').text(poolName).html() + '</a></td>' +
                '<td>' + $('<div>').text(pool.status || '').html() + '</td>' +
                '<td>' + pool.workerCount + '</td>' +
                '<td>' + pool.waiting + '</td>' +
                '<td>' + pool.inQueue + '</td>' +
                '<td>' + pool.processed + '</td>' +
                '<td>' + pool.fail + '</td>' +
                '<td>' + lastError + '</td>' +
                '</tr>'
            );
        }
        $('#poolTableBody').html(rows.join(''));
    }

    updateCommandButtons(status) {
        var waitingStop = status === 'WaitingStop';
        var active = status === 'Active';
        $('#btnServerStart').prop('disabled', waitingStop || active);
        $('#btnServerStop').prop('disabled', waitingStop || !active);
    }

    addTestLoad() {

        var _this = this;
        $.ajax(
            {
                url: '/JobMan/Home/AddLoadTest',
                type: 'GET',
                traditional: true,
                success: function (result) {
                    alert('added');
                },
                error: function (xhr, status, error) {
                    console.log(xhr);
                    console.log(status);
                    console.log(error);

                    //alert(error);
                }
            }
        );
    }

}

class JobListPage {

    poolName = '';
    status = '';
    skip = 0;
    take = 50;
    total = 0;
    selectedId = 0;
    listHandle = null;
    detailHandle = null;
    loadingList = false;
    loadingDetail = false;

    constructor() {
        this.init();
    }

    init() {
        var _this = this;
        var params = new URLSearchParams(window.location.search);
        this.poolName = params.get('pool') || '';
        $('#jobPoolName').text(this.poolName || '-');
        $('#jobStatusFilter').on('change', function () {
            _this.status = $(this).val() || '';
            _this.skip = 0;
            _this.loadList();
        });
        $('#btnJobPrev').on('click', function () {
            if (_this.skip <= 0)
                return;
            _this.skip = Math.max(0, _this.skip - _this.take);
            _this.loadList();
        });
        $('#btnJobNext').on('click', function () {
            if (_this.skip + _this.take >= _this.total)
                return;
            _this.skip = _this.skip + _this.take;
            _this.loadList();
        });
        $('#jobTableBody').on('click', 'tr[data-id]', function () {
            var id = parseInt($(this).attr('data-id'), 10);
            if (id)
                _this.openDetail(id);
        });
        $('#btnJobDetailClose').on('click', function () {
            _this.closeDetail();
        });
        $('#btnJobCancel').on('click', function () {
            _this.cancelJob();
        });
        $('#btnJobRerun').on('click', function () {
            _this.rerunJob();
        });

        if (!this.poolName) {
            $('#btnJobPrev').prop('disabled', true);
            $('#btnJobNext').prop('disabled', true);
            this.loadPoolPicker();
            return;
        }

        this.loadList();
        this.listHandle = setInterval(function () {
            _this.loadList();
        }, 2000);
    }

    showError(message) {
        if (!message) {
            $('#jobPageError').attr('hidden', true).text('');
            return;
        }
        $('#jobPageError').removeAttr('hidden').text(message);
    }

    formatTime(value) {
        if (!value)
            return '-';
        var date = new Date(value);
        if (isNaN(date.getTime()) || date.getFullYear() < 1900)
            return '-';
        return date.toLocaleString();
    }

    escapeHtml(value) {
        return $('<div>').text(value == null ? '' : String(value)).html();
    }

    async loadPoolPicker() {
        $('#jobPoolPicker').removeAttr('hidden');
        try {
            var response = await fetch('/jobman/metrics/dashboard');
            if (!response.ok)
                throw new Error('Pool list failed: ' + response.status);
            var result = await response.json();
            var pools = result.pools || [];
            var links = [];
            for (var i = 0; i < pools.length; i++) {
                var name = pools[i].name || '';
                links.push('<a class="jobman-pool-link" href="/jobman/jobs?pool=' + encodeURIComponent(name) + '">' + this.escapeHtml(name) + '</a>');
            }
            $('#jobPoolPicker').html(links.length ? links.join('') : 'No pools');
            this.showError('');
        }
        catch (error) {
            this.showError('Pool list could not be loaded.');
            console.log(error);
        }
    }

    async loadList() {
        if (!this.poolName || this.loadingList)
            return;
        this.loadingList = true;
        var url = '/jobman/jobs/list?pool=' + encodeURIComponent(this.poolName) +
            '&status=' + encodeURIComponent(this.status) +
            '&skip=' + this.skip +
            '&take=' + this.take;
        try {
            var response = await fetch(url);
            if (!response.ok)
                throw new Error('Job list failed: ' + response.status);
            var result = await response.json();
            this.total = result.total || 0;
            this.renderList(result.items || []);
            var from = this.total === 0 ? 0 : this.skip + 1;
            var to = Math.min(this.skip + this.take, this.total);
            $('#jobPageInfo').text(from + '-' + to + ' / ' + this.total);
            $('#btnJobPrev').prop('disabled', this.skip <= 0);
            $('#btnJobNext').prop('disabled', this.skip + this.take >= this.total);
            this.showError('');
        }
        catch (error) {
            this.showError('Job list could not be loaded.');
            console.log(error);
        }
        finally {
            this.loadingList = false;
        }
    }

    renderList(items) {
        var rows = [];
        for (var i = 0; i < items.length; i++) {
            var item = items[i];
            var method = ((item.classType || '') + ' / ' + (item.methodName || '')).trim();
            rows.push(
                '<tr data-id="' + item.id + '" class="jobman-job-row">' +
                '<td>' + item.id + '</td>' +
                '<td>' + this.escapeHtml(item.status || '') + '</td>' +
                '<td>' + this.escapeHtml(method) + '</td>' +
                '<td>' + this.escapeHtml(item.tag || '') + '</td>' +
                '<td>' + this.escapeHtml(this.formatTime(item.nextExecuteTime)) + '</td>' +
                '<td>' + this.escapeHtml(this.formatTime(item.lastExecuteTime)) + '</td>' +
                '<td>' + item.retryCount + '</td>' +
                '<td>' + item.processTimeMs + '</td>' +
                '<td>' + this.escapeHtml(item.description || '') + '</td>' +
                '</tr>'
            );
        }
        $('#jobTableBody').html(rows.join(''));
    }

    async openDetail(id) {
        this.selectedId = id;
        $('#jobDetailPanel').removeAttr('hidden');
        await this.loadDetail();
        var _this = this;
        if (this.detailHandle)
            clearInterval(this.detailHandle);
        this.detailHandle = setInterval(function () {
            _this.loadDetail();
        }, 2000);
    }

    closeDetail() {
        this.selectedId = 0;
        if (this.detailHandle) {
            clearInterval(this.detailHandle);
            this.detailHandle = null;
        }
        $('#jobDetailPanel').attr('hidden', true);
    }

    async loadDetail() {
        if (!this.selectedId || this.loadingDetail)
            return;
        this.loadingDetail = true;
        try {
            var response = await fetch('/jobman/jobs/detail?pool=' + encodeURIComponent(this.poolName) + '&id=' + this.selectedId);
            if (!response.ok)
                throw new Error('Job detail failed: ' + response.status);
            var item = await response.json();
            this.renderDetail(item);
            this.showError('');
        }
        catch (error) {
            this.showError('Job detail could not be loaded.');
            console.log(error);
        }
        finally {
            this.loadingDetail = false;
        }
    }

    renderDetail(item) {
        $('#jobDetailId').text(item.id);
        var args = item.argumentValues ? JSON.stringify(item.argumentValues) : '';
        var types = item.propertyTypes ? item.propertyTypes.join(', ') : '';
        var fields = [
            ['Status', item.status],
            ['Type', item.type],
            ['Pool', item.pool],
            ['Class', item.classType],
            ['Method', item.methodName],
            ['Tag', item.tag],
            ['Schedule', item.schedule],
            ['Cron', item.cron],
            ['Next', this.formatTime(item.nextExecuteTime)],
            ['Last', this.formatTime(item.lastExecuteTime)],
            ['Retry', item.retryCount],
            ['Duration', item.processTimeMs],
            ['Description', item.description],
            ['Parameter types', types],
            ['Arguments', args]
        ];
        var html = [];
        for (var i = 0; i < fields.length; i++) {
            html.push('<div><dt>' + this.escapeHtml(fields[i][0]) + '</dt><dd>' + this.escapeHtml(fields[i][1] == null ? '' : fields[i][1]) + '</dd></div>');
        }
        $('#jobDetailFields').html(html.join(''));
        $('#btnJobCancel').prop('disabled', !item.canCancel);
        $('#btnJobRerun').prop('disabled', !item.canRerun);
    }

    async cancelJob() {
        if (!this.selectedId)
            return;
        if (!window.confirm('Cancel this waiting job?'))
            return;
        await this.sendJobCommand('/jobman/jobs/cancel');
    }

    async rerunJob() {
        if (!this.selectedId)
            return;
        if (!window.confirm('Rerun this job?'))
            return;
        await this.sendJobCommand('/jobman/jobs/rerun');
    }

    async sendJobCommand(url) {
        try {
            var response = await fetch(url, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ pool: this.poolName, id: this.selectedId })
            });
            if (response.status === 409) {
                var conflict = await response.json();
                this.showError(conflict.message || 'Job status changed.');
            }
            else if (!response.ok) {
                this.showError('Command failed: ' + response.status);
            }
            else {
                this.showError('');
            }
            await this.loadDetail();
            await this.loadList();
        }
        catch (error) {
            this.showError('Command failed.');
            console.log(error);
        }
    }
}

class WorkGraph {

    chartElement = null;
    chartObject = null;
    data = {};
    chartData = null;
    seriesNames = [];

    static getInstance(parentElement, seriesNames) {
        var _element = $(parentElement);
        var plugin = _element.data('workGraphPlugin');
        if (plugin === undefined) {
            plugin = new WorkGraph(_element, seriesNames);
            _element.data('workGraphPlugin', plugin);
        }

        return plugin;
    }

    constructor(parentElement, seriesNames) {
        console.log("Chart construct");
        this.chartElement = $(parentElement);

        if (seriesNames != undefined && seriesNames != null)
            this.init(seriesNames)
    }

    getRandomColor() {
        //https://stackoverflow.com/questions/43193341/how-to-generate-random-pastel-or-brighter-color-in-javascript#43195379
        var colors = [];
        var hue = Math.random();
        var saturate = Math.random();
        var bright = Math.random();

        colors.fill = "hsl(" + 360 * hue + ',' +
            (25 + 70 * saturate) + '%,' +
            (85 + 10 * bright) + '%)'


        colors.stroke = "hsl(" + 360 * hue + ',' +
            (25 + 10 * saturate) + '%,' +
            (65 + 10 * bright) + '%)'

        return colors;
    }

    getColorFromPalette(index) {
        var indexMod = index % 8;

        var color = {
            fill: colorPalette5[indexMod],
            stroke: null
        }

        color.stroke = pSBC(-0.2, color.fill);

        if (!color.stroke)
            color.stroke = color.fill;

        return color;
    }

    initData(seriesNames) {
        var _datasets = [];

        for (var i = 0; i < seriesNames.length; i++) {
            var name = seriesNames[i];

            var color = this.getColorFromPalette(i);
            var dataset = {
                label: name,
                name: name,
                backgroundColor: color.fill,
                pointBackgroundColor: color.fill,
                borderColor: color.stroke,
                borderWidth: 1,
                pointHighlightStroke: color.fill,
                borderCapStyle: 'butt',
                pointRadius: 1,
                data: []
            }

            _datasets.push(dataset);
        }

        this.chartData = {
            labels: [],
            datasets: _datasets
        };
    }

    init(seriesNames) {
        console.log("Chart init");
        //Chart.defaults.scales.linear.min = 0;
        //Chart.defaults.scales.linear.suggestedMax = 0;

        this.initData(seriesNames);

        var settings = {
            type: 'line',
            data: this.chartData,
            options: {
                responsive: true,
                scales: {
                    yAxes: [{
                        stacked: true,
                        beginAtZero: true,
                        //min: 0,
                        //suggestedMax: 100,
                        ticks: {
                            suggestedMax: 30,
                            beginAtZero: true,
                            stepSize: 1,
                            callback: function (value) { if (value % 1 === 0) { return value; } }
                        },
                        gridLines: {
                            color: '#fbfefb'
                        },
                        grid: {
                            color: '#fbfefb'
                            //drawOnChartArea: false
                        },
                    }],
                    xAxes: [{
                        ticks: {
                            display: true,
                            autoSkip: true,
                            maxTicksLimit: 8,
                            maxRotation: 0
                        },
                        gridLines: {
                            color: '#fbfefb'
                        },
                        grid: {
                            color: '#fbfefb'
                            //drawOnChartArea: false
                        },
                    }],
                    y: {
                        min: 0,
                        suggestedMax: 100
                    }
                },
                animation: {
                    duration: 0,
                },
                elements: {
                    line: {
                        tension: 0.1
                    }
                },

            }
        };

        this.chartObject = new Chart(this.chartElement, settings);
    }



    updateChartFullData(data) {

        /*
            var data[time] = {
                SeriesName1: value1,
                SeriesName2: value2,
            }
        */

        var seriesTimings = Object.getOwnPropertyNames(data);
        var seriesValues = {};
        var labels = [];
        for (var labelIndex = 0; labelIndex < seriesTimings.length; labelIndex++) {
            labels.push(this.formatTimeLabel(seriesTimings[labelIndex]));
        }

        this.chartObject.data.labels = labels;

        for (var i = 0; i < seriesTimings.length; i++) {
            var time = seriesTimings[i];
            var seriesData = data[time];

            for (var k = 0; k < this.seriesNames.length; k++) {
                var serieName = this.seriesNames[k];
                var value = seriesData[serieName];
                if (value === undefined)
                    value = 0;

                var serieValueSet = seriesValues[serieName];
                if (serieValueSet === undefined) {
                    seriesValues[serieName] = serieValueSet = [];
                }

                serieValueSet.push(value);
            }
        }

        for (var i = 0; i < this.chartObject.data.datasets.length; i++) {
            var datasetOnChart = this.chartObject.data.datasets[i];
            var serieValueSet = seriesValues[datasetOnChart.name];
            datasetOnChart.data = serieValueSet;
        }


        this.chartObject.update();
    }

    createWindow() {
        var dataTimings = Object.getOwnPropertyNames(this.data);
        //debugger;
        while (dataTimings.length > 100) {
            var timing = dataTimings[0];
            delete this.data[timing];
            dataTimings = Object.getOwnPropertyNames(this.data);
        }

        //debugger;
        var refTime = null;
        if (dataTimings.length == 0)
            refTime = new Date();
        else
            refTime = new Date(dataTimings[0]);

        var timingCount = dataTimings.length;
        while (timingCount < 100) {
            //new Date().toJSON().slice(0, 19);
            refTime.setSeconds(refTime.getSeconds() - 1);
            var refTimeStr = refTime.toJSON().slice(0, 19);
            var newDataItem = {};

            for (var k = 0; k < this.seriesNames.length; k++) {
                var serieName = this.seriesNames[k];
                newDataItem[serieName] = 0;
            }

            this.data[refTimeStr] = newDataItem;
            timingCount++;
        }
    }

    formatTimeLabel(value) {
        var date = new Date(value);
        if (isNaN(date.getTime()))
            return value;

        var hours = String(date.getHours()).padStart(2, '0');
        var minutes = String(date.getMinutes()).padStart(2, '0');
        var seconds = String(date.getSeconds()).padStart(2, '0');
        return hours + ':' + minutes + ':' + seconds;
    }

    seriesKey(seriesData) {
        return Object.getOwnPropertyNames(seriesData || {}).join('|');
    }

    update(seriesData) {
        seriesData = seriesData || {};
        var nextSeriesNames = [];
        var seriesDataParts = Object.getOwnPropertyNames(seriesData);
        for (var i = 0; i < seriesDataParts.length; i++) {
            var poolName = seriesDataParts[i];
            nextSeriesNames.push(poolName);
        }

        var seriesChanged = nextSeriesNames.join('|') !== this.seriesNames.join('|');
        this.seriesNames = nextSeriesNames;

        if (this.chartObject === null || seriesChanged) {
            if (this.chartObject !== null)
                this.chartObject.destroy();
            this.chartObject = null;
            this.init(this.seriesNames);
        }
        /*
        var data[time] = {
            SeriesName1: value1,
            SeriesName2: value2,
        }
        */

        for (var i = 0; i < seriesDataParts.length; i++) {
            var serieName = seriesDataParts[i];
            var serieData = seriesData[serieName];

            if (this.data[serieData.time] === undefined) {
                this.data[serieData.time] = {};
            }

            this.data[serieData.time][serieName] = serieData.processed;
        }

        this.createWindow();

        this.updateChartFullData(this.data);

        //https://www.chartjs.org/docs/latest/developers/updates.html




    }

}
