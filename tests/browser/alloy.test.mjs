import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { after, before, test } from 'node:test';
import { chromium } from 'playwright';

const state = JSON.parse(await readFile(process.env.ALLOY_MANIFEST, 'utf8'));
const major = Number(process.env.ALLOY_CMS);
const [plan, track] = state.sites;
let browser;
let page;

before(async () => {
    browser = await chromium.launch({ executablePath: process.env.ALLOY_CHROME_PATH, args: ['--no-proxy-server'] });
    page = await browser.newPage();
    page.setDefaultTimeout(30_000);
    console.log(`CMS ${state.cms}, UI ${state.ui}, .NET ${state.runtime}, Chromium ${browser.version()}`);
});
after(async () => { await browser?.close(); });

test('host uses the requested CMS, editor and .NET runtime', () => {
    assert.equal(parseInt(state.cms), major);
    assert.equal(parseInt(state.ui), major);
    assert.equal(parseInt(state.runtime), major === 12 ? 8 : 10);
    assert.notEqual(plan.productId, track.productId);
    assert.notEqual(plan.categoryId, track.categoryId);
});

for (const site of [plan, track]) {
    test(`${site.name} routes the start page and its published Alloy product link`, async () => {
        assert.equal((await page.goto(site.url)).status(), 200);
        assert.equal(await page.locator('h1').innerText(), `Alloy ${site.name} team`);
        assert.equal(await page.locator('main').getAttribute('data-site'), site.name);
        assert.equal(await page.locator('main').getAttribute('data-type'), 'StartPage');
        await page.getByRole('link', { name: `Alloy ${site.name}` }).click();
        assert.equal(new URL(page.url()).host, new URL(site.url).host);
        assert.match(new URL(page.url()).pathname, /^\/(?:en\/)?product\/$/);
        assert.equal(await page.locator('main').getAttribute('data-type'), 'ProductPage');
        assert.equal(await page.locator('h1').innerText(), `Alloy ${site.name}`);
    });
    test(`${site.name} renders the common Razor view for its own Standard Page`, async () => {
        assert.equal((await page.goto(new URL('en/about/', site.url).href)).status(), 200);
        assert.equal(await page.locator('[data-template="standard"] h1').innerText(), `About the ${site.name} team`);
        assert.equal(await page.locator('main').getAttribute('data-type'), 'StandardPage');
        assert.match(await page.locator('.clearfix').innerText(), /effectiveness of project teams/);
    });
}

test('alternating hosts retain distinct ProductPage Razor views, Alloy copy and CSS', async () => {
    const expected = {
        Plan: ['plan-product', 'Project planning', 'Planning is crucial', 'rgb(22, 76, 132)'],
        Track: ['track-product', 'Shared timeline', 'Sales figures', 'rgb(31, 116, 91)'],
    };
    for (const site of [plan, track, plan, track]) {
        const [view, point, body, color] = expected[site.name];
        assert.equal((await page.goto(new URL('en/product/', site.url).href)).status(), 200);
        assert.equal(await page.locator('.product').getAttribute('data-template'), view);
        assert.equal(await page.locator('.product li').first().innerText(), point);
        assert.ok((await page.locator('.clearfix').innerText()).includes(body));
        assert.equal(await page.locator('.product').evaluate(el => getComputedStyle(el).borderLeftColor), color);
    }
});

test('static files resolve through the site provider and fall back to the shared web root', async () => {
    for (const site of [plan, track]) {
        await page.goto(site.url);
        const assets = await page.evaluate(async () => {
            const paths = ['/css/shared.css', '/css/planning.css', '/css/missing.css'];
            return Promise.all(paths.map(async path => {
                const response = await fetch(path);
                return [response.status, await response.text()];
            }));
        });
        assert.equal(assets[0][0], 200);
        assert.match(assets[0][1], /system-ui/);
        assert.equal(assets[1][0], site.name === 'Plan' ? 200 : 404);
        assert.equal(assets[2][0], 404);
    }
});

const editorPath = major === 12 ? '/EPiServer/CMS/' : '/Optimizely/CMS/';

for (const site of [plan, track]) {
    test(`${site.name} native editor scopes Product topics to its own category tree`, async () => {
        const editPage = await browser.newPage();
        editPage.setDefaultTimeout(30_000);
        try {
            await editPage.goto(new URL(editorPath, site.url).href);
            await editPage.locator('input[name="UserName"]').fill(state.editor);
            await editPage.locator('input[type="password"]').fill(process.env.ALLOY_EDITOR_PASSWORD);
            await editPage.locator('input[type="submit"], button[type="submit"]').first().click();
            await editPage.waitForURL(url => url.pathname.toLowerCase().startsWith(editorPath.toLowerCase()));
            // Open the deep link in a new document. The editor's asynchronous initial site
            // selection can overwrite a hash change inside the landing page during login.
            await editPage.goto('about:blank');
            const edit = new URL(editorPath, site.url);
            edit.hash = `context=epi.cms.contentdata:///${site.productId}&viewsetting=viewlanguage:///en`;
            await editPage.goto(edit.href);
            if (major === 12) {
                await editPage.getByTitle('All Properties', { exact: true }).click();
            } else {
                await editPage.getByTitle('Select view', { exact: true }).waitFor();
            }
            const row = major === 12 ? '.epi-form-container__section__row--field' : '.form-component';
            const field = editPage.locator(row).filter({ has: editPage.getByText('Product topics', { exact: true }) });
            const widget = field.locator('.epi-categorySelector');
            const configuration = await widget.evaluate(node => {
                const selector = window.require('dijit/registry').byNode(node);
                return { root: selector.root, multiple: selector.multiple, readOnly: selector.readOnly };
            });
            assert.deepEqual(configuration, { root: site.categoryId, multiple: true, readOnly: false });
            await widget.locator('[data-dojo-attach-point="button"]').click();
            const dialog = editPage.getByRole('dialog');
            const topic = `${site.name} releases`;
            const topicNode = dialog.getByText(topic, { exact: true });
            await topicNode.waitFor();
            assert.equal(await dialog.getByText(site === plan ? 'Track releases' : 'Plan releases', { exact: true }).count(), 0);
            await topicNode.click();
            const update = editPage.waitForResponse(response => {
                const method = response.request().method();
                return ['POST', 'PUT', 'PATCH'].includes(method) && /\/stores\/contentdata(?:\/|\?|$)/i.test(response.url());
            });
            const [saved] = await Promise.all([
                update,
                dialog.getByRole('button', { name: 'OK', exact: true }).click(),
            ]);
            assert.ok(saved.ok(), `Content store returned ${saved.status()}`);
            await widget.getByText(topic, { exact: true }).waitFor();
            await editPage.reload();
            await widget.getByText(topic, { exact: true }).waitFor();
            assert.equal(await widget.locator('[data-epi-category-id]').getAttribute('data-epi-category-id'), String(site.topicId));
        } catch (error) {
            console.error('Editor URL', editPage.url());
            console.error('Editor UI', (await editPage.locator('body').innerText()).slice(0, 2200));
            console.error('Editor controls', await editPage.locator('[title]:visible').evaluateAll(els => els.map(e => e.title).filter(Boolean).slice(0, 80)));
            throw error;
        } finally {
            await editPage.close();
        }
    });
}
