// Run with node --test tests/analysis.js. The fixture models only visible page elements.
const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const script = fs.readFileSync(path.join(__dirname, '..', 'WorkTable.js'), 'utf8');

function capture(hostname, fields, values, selected = '', editable = false) {
    const visible = { getClientRects: () => [1] };
    const row = { ...visible, querySelectorAll: () => values.map(innerText => ({ innerText })) };
    const table = { ...visible, querySelectorAll: selector => selector.startsWith('thead')
        ? fields.map(innerText => ({ innerText })) : [row] };
    return vm.runInNewContext(script, {
        document: { activeElement: { matches: () => editable }, querySelectorAll: () => [table] },
        location: { hostname, pathname: '/' },
        getComputedStyle: () => ({ visibility: 'visible' }),
        window: { getSelection: () => ({ isCollapsed: !selected, toString: () => selected }) }
    });
}
test('reads named columns from the creator page and preserves missing interactions', () => {
    assert.equal(capture('creator.douyin.com', ['播放量', '作品标题'], ['0', '我的视频']), '我的视频\t0\t');
    assert.equal(capture('member.bilibili.com', ['标题', '互动数','观看量'], ['食谱', '12','1.2万']), '食谱\t1.2万\t12');
});
test('does not treat feed tables or unrelated columns as personal performance', () => {
    assert.equal(capture('www.bilibili.com', ['标题', '播放量'], ['热门', '300']), '');
    assert.equal(capture('creator.douyin.com', ['标题', '粉丝数'], ['测试', '300']), '');
});
test('prefers intentional selection and excludes editable fields', () => {
    assert.equal(capture('x.com', [], [], '选中的作品'), '选中的作品');
    assert.equal(capture('x.com', [], [], '未发的私信', true), '');
});
