const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

// Exercise the controller's query/error contract without a browser or npm dependencies.
// Real FormData supplies the repeated-value behavior; only the HTML form input is stubbed.
function controllerFor(entries, selects = []) {
   let Controller;
   class Select {}
   class ReportFormData extends FormData {
      constructor(form) {
         super();
         form.entries.forEach(([name, value]) => this.append(name, value));
      }
   }
   const navigations = [];
   const context = {
      Stimulus: { Controller: class {}, Application: { start: () => ({ register: (_, type) => { Controller = type; } }) } },
      FormData: ReportFormData, URL, URLSearchParams,
      CustomEvent: class { constructor(type, init) { this.type = type; this.detail = init.detail; } },
      HTMLSelectElement: Select,
      window: { location: { href: 'http://localhost/report', assign: url => navigations.push(url) } },
      document: { getElementById: () => null }
   };
   vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../src/OrchardCore.Transformalize/wwwroot/Scripts/report-controller.js'), 'utf8'), context);
   const controller = new context.window.TransformalizeReportControllers.report();
   const inputs = Object.fromEntries(entries.map(([name]) => [name, selects.includes(name) ? new Select() : { disabled: false }]));
   controller.pageSizesValue = [20, 25, 50, 100];
   controller.defaultSizeValue = 20;
   controller.formTarget = { entries, elements: { namedItem: name => inputs[name] } };
   controller.element = { setAttribute() {}, dispatchEvent() {} };
   controller.searchTarget = { disabled: true };
   controller.statusTarget = { textContent: '' };
   controller.errorTarget = { hidden: true };
   return { controller, inputs, navigations };
}

function query(controller) {
   const event = { detail: { elt: controller.formTarget } };
   controller.configureRequest(event);
   return new URLSearchParams(event.detail.parameters);
}

test('queries trim text, omit defaults, and preserve repeated facet values', () => {
   const { controller, inputs } = controllerFor([
      ['Name', '  Ada & Bob  '], ['Category', 'A'], ['Category', 'B'],
      ['All', '*'], ['t-page', '1'], ['t-sort', '0d'], ['t-size', '25'],
      ['t-edit', 'r.A~o.B.A'], ['r', 'Report filter'], ['size', 'Large'], ['page', 'Cover'], ['c', 'Red'], ['t', 'Orders'],
      ['Records', '123'], ['select-all', 'on']
   ], ['Category', 'All']);
   const result = query(controller);
   assert.equal(result.get('Name'), 'Ada & Bob');
   assert.deepEqual(result.getAll('Category'), ['A', 'B']);
   assert.equal(result.get('t-sort'), '0d');
   assert.equal(result.get('t-size'), '25');
   assert.equal(result.get('t-edit'), 'r.A~o.B.A');
   assert.equal(result.get('r'), 'Report filter');
   assert.equal(result.get('size'), 'Large');
   assert.equal(result.get('page'), 'Cover');
   assert.equal(result.get('c'), 'Red');
   assert.equal(result.get('t'), 'Orders');
   for (const name of ['All', 't-page', 'Records', 'select-all']) assert.equal(result.has(name), false);
   assert.equal(inputs.Name.disabled, false);
   assert.equal(query(controller).toString(), result.toString(), 'repeated requests must not mutate or disable the form');
});

test('choosing All omits every wildcard and keeps focus metadata', () => {
   const { controller } = controllerFor([['Category', '*'], ['Other', '*'], ['t-last', 'Category'], ['t-page', '1']], ['Category', 'Other']);
   controller.pageValue = 1;
   controller.formTarget.requestSubmit = () => {};
   controller.selectChanged({ name: 'Category', multiple: false, selectedOptions: ['*'] });
   const result = query(controller);
   assert.equal(result.has('Category'), false);
   assert.equal(result.has('Other'), false);
   assert.equal(result.get('t-last'), 'Category');
});

test('Clear removes wildcard facets, preserves sort and size, and leaves form controls enabled', () => {
   const facets = ['day', 'dayofweek', 'hour', 'district', 'beat', 'grid', 'ucr_ncic_code', 'geojson-color'];
   const { controller, inputs } = controllerFor([
      ['t-sort', 'Id.d'], ['t-size', '25'], ...facets.map(name => [name, '*']), ['t-last', ''], ['t-page', '1']
   ], facets);
   controller.widgets = { clear() {} };
   controller.formTarget.querySelectorAll = () => [];
   controller.pageValue = 1;
   controller.formTarget.requestSubmit = () => {};
   controller.clear();
   assert.equal(query(controller).toString(), 't-sort=Id.d&t-size=25');
   assert.equal(controller.field('t-last').value, '');
   for (const input of Object.values(inputs)) assert.equal(!!input.disabled, false);
});

test('wildcards are omitted individually without dropping concrete repeated choices or page zero', () => {
   const { controller } = controllerFor([['Category', 'A'], ['Category', '*'], ['Category', 'B'], ['Other', ' * '], ['Name', 'Ada*'], ['t-page', '0']], ['Category', 'Other']);
   const result = query(controller);
   assert.deepEqual(result.getAll('Category'), ['A', 'B']);
   assert.equal(result.has('Other'), false);
   assert.equal(result.get('Name'), 'Ada*', 'only the whole-value wildcard is noise');
   assert.equal(result.get('t-page'), '0');
});

test('downloads add a cache-buster alongside an unprefixed random filter', () => {
   const { controller, navigations } = controllerFor([]);
   controller.download({
      currentTarget: { href: '/t/report/stream/csv/demo?random=sample' },
      preventDefault() {}
   });

   const url = new URL(navigations[0]);
   assert.equal(url.searchParams.get('random'), 'sample');
   assert.equal(url.searchParams.getAll('t-random').length, 1);
});

test('failed requests reenable search and show an actionable error', () => {
   const { controller } = controllerFor([]);
   controller.afterRequest({ detail: { elt: controller.formTarget, failed: true } });
   assert.equal(controller.searchTarget.disabled, false);
   assert.equal(controller.errorTarget.hidden, false);
   assert.match(controller.statusTarget.textContent, /could not be refreshed/);
});

test('login/diagnostic HTML navigates the full page instead of replacing the report', () => {
   const { controller, navigations } = controllerFor([]);
   const event = { detail: { target: controller.element, shouldSwap: true, xhr: {
      status: 200, responseURL: '/Login?ReturnUrl=report', getResponseHeader: () => null
   } } };
   controller.beforeSwap(event);
   assert.equal(event.detail.shouldSwap, false);
   assert.deepEqual(navigations, ['/Login?ReturnUrl=report']);
});

test('native multiple choices stage until Search, with immediate refresh for single or empty selection', () => {
   const { controller } = controllerFor([['t-page', '3'], ['t-last', '']]);
   const submitted = [];
   controller.pageValue = 1;
   controller.formTarget.requestSubmit = () => submitted.push(controller.field('t-last').value);
   controller.selectChanged({ name: 'Category', multiple: true, selectedOptions: ['A', 'B'] });
   assert.equal(controller.field('t-page').value, 1);
   assert.equal(submitted.length, 0);
   controller.filterSearch({ detail: { name: 'Category' } });
   assert.deepEqual(submitted, ['Category']);
   controller.selectChanged({ name: 'Category', multiple: true, selectedOptions: [] });
   controller.selectChanged({ name: 'Reason', multiple: false, selectedOptions: ['A'] });
   assert.deepEqual(submitted, ['Category', 'Category', 'Reason']);
   controller.clearing = true;
   controller.selectChanged({ name: 'Category', multiple: true, selectedOptions: [] });
   assert.equal(submitted.length, 3, 'Clear resets all selects before one coordinated request');
});

test('full-page display modes use the same cleaned query contract as table fragments', () => {
   const { controller, navigations, inputs } = controllerFor([
      ['Name', '  Ada & Bob  '], ['Category', 'A'], ['Category', 'B'],
      ['t-edit', 'h.order_id~r.B'], ['Note', '%7E'],
      ['t-page', '1'], ['Wildcard', '*'], ['t-sort', '0d'], ['t-chart-type', 'bar'], ['t-chart-legend', 'false'], ['Records', '42']
   ]);
   controller.pageValue = 1;
   controller.formTarget.method = 'get';
   controller.formTarget.action = 'https://example.test/tenant/t/report/chart/demo';
   controller.formTarget.hasAttribute = () => false;
   let prevented = 0;
   controller.prepare({ target: controller.formTarget, submitter: controller.searchTarget, preventDefault() { prevented++; } });
   const url = new URL(navigations[0]);
   assert.equal(prevented, 1);
   assert.equal(url.pathname, '/tenant/t/report/chart/demo');
   assert.equal(url.searchParams.get('Name'), 'Ada & Bob');
   assert.match(url.search, /t-edit=h\.order_id~r\.B/);
   assert.equal(url.searchParams.get('Note'), '%7E');
   assert.deepEqual(url.searchParams.getAll('Category'), ['A', 'B']);
   assert.equal(url.searchParams.get('t-chart-type'), 'bar');
   assert.equal(url.searchParams.get('t-chart-legend'), 'false');
   assert.equal(url.searchParams.get('t-sort'), '0d');
   assert.equal(url.searchParams.has('Wildcard'), false);
   assert.equal(url.searchParams.has('Records'), false);
   assert.equal(url.searchParams.has('t-page'), false);
   assert.equal(inputs.Name.disabled, false);
});

test('table submissions remain owned by htmx and native POSTs are never intercepted', () => {
   const { controller, navigations } = controllerFor([['t-page', '2']]);
   let prevented = 0;
   controller.formTarget.method = 'get';
   controller.formTarget.hasAttribute = () => true;
   controller.prepare({ target: controller.formTarget, preventDefault() { prevented++; } });
   controller.formTarget.method = 'post';
   controller.formTarget.hasAttribute = () => false;
   controller.prepare({ target: controller.formTarget, preventDefault() { prevented++; } });
   assert.equal(prevented, 0);
   assert.deepEqual(navigations, []);
});

test('chart controls retain the other display options and use one report submission', () => {
   const { controller } = controllerFor([['t-chart-type', 'doughnut'], ['t-chart-legend', 'true'], ['t-chart-pct', 'false'], ['t-page', '3']]);
   for (const [name, value] of controller.formTarget.entries) controller.field(name).value = value;
   let submissions = 0;
   controller.formTarget.requestSubmit = () => submissions++;
   controller.chartType({ params: { type: 'hbar' }, preventDefault() {} });
   assert.equal(controller.field('t-chart-type').value, 'hbar');
   controller.chartToggle({ params: { field: 't-chart-legend' } });
   assert.equal(controller.field('t-chart-legend').value, 'false');
   controller.chartToggle({ params: { field: 't-chart-pct' } });
   assert.equal(controller.field('t-chart-pct').value, 'true');
   assert.equal(controller.field('t-chart-type').value, 'hbar');
   assert.equal(controller.field('t-page').value, 1);
   assert.equal(submissions, 3);
});

test('chart point filtering shares cleanup and preserves repeated real filters', () => {
   const { controller, navigations } = controllerFor([
      ['district', '*'], ['day', '*'], ['Category', 'A'], ['Category', 'B'], ['t-size', '25'], ['t-page', '3']
   ], ['district', 'day', 'Category']);
   controller.formTarget.action = 'http://localhost/tenant/t/report/chart/crime';
   controller.chartFilter({ detail: { name: 'district', value: '7' } });
   const url = new URL(navigations[0]);
   assert.equal(url.pathname, '/tenant/t/report/chart/crime');
   assert.equal(url.searchParams.has('day'), false);
   assert.equal(url.searchParams.has('t-page'), false);
   assert.equal(url.searchParams.get('district'), '7');
   assert.deepEqual(url.searchParams.getAll('Category'), ['A', 'B']);
});

test('chart clicks dispatch filtering to the shared controller', async () => {
   let chart;
   const events = [];
   const canvas = { style: {}, dataset: { labels: '["7","8"]', values: '[1,2]', parameterName: 'district', chartTitle: 'District' }, dispatchEvent: event => events.push(event) };
   const context = {
      document: { querySelectorAll: () => [canvas] },
      Chart: class { constructor(element, config) { this.config = config; this.data = config.data; chart = this; } },
      CustomEvent: class { constructor(type, init) { this.type = type; Object.assign(this, init); } },
      requestAnimationFrame() {}
   };
   await vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../src/OrchardCore.Transformalize/wwwroot/Scripts/chart/charts-loader.js'), 'utf8'), context);
   chart.config.options.onClick({}, []);
   assert.equal(events.length, 0);
   chart.config.options.onClick({}, [{ index: 0 }]);
   assert.equal(events[0].type, 'report-chart:filter');
   assert.equal(events[0].bubbles, true);
   assert.equal(events[0].detail.name, 'district');
   assert.equal(events[0].detail.value, '7');
});

test('configured default sizes are omitted and only genuine nondefault choices remain', () => {
   for (const [chosen, expected] of [['25', null], ['50', '50'], ['1', null], ['75', null], ['bad', null], ['10000', '100']]) {
      const { controller } = controllerFor([['t-size', chosen], ['t-sort', 'Id.d']]);
      controller.pageSizesValue = [25, 50, 100];
      controller.defaultSizeValue = 25;
      assert.equal(query(controller).get('t-size'), expected, chosen);
      assert.equal(query(controller).get('t-sort'), 'Id.d');
   }
});

test('chart filtering never serializes its one-row fetch size as the report preference', () => {
   const { controller, navigations } = controllerFor([['t-size', '25'], ['district', '*'], ['t-page', '1']]);
   controller.pageSizesValue = [25, 50, 100];
   controller.defaultSizeValue = 25;
   controller.formTarget.action = 'http://localhost/t/report/chart/crime';
   controller.chartFilter({ detail: { name: 'district', value: '7' } });
   assert.equal(new URL(navigations[0]).search, '?district=7');
});
