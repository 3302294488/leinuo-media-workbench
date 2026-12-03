(() => {
    const visible = node => node.getClientRects().length > 0 && getComputedStyle(node).visibility !== 'hidden';
    const compact = value => value.trim().replace(/\s+/g, ' ');
    const selection = window.getSelection();
    if (selection && !selection.isCollapsed && !document.activeElement?.matches('input, textarea, [contenteditable=true]')) {
        const text = selection.toString().trim();
        if (text) return text.length <= 30000 ? text : '';
    }
    const creator = ['creator.douyin.com', 'creator.xiaohongshu.com', 'member.bilibili.com', 'analytics.x.com'];
    if (!creator.includes(location.hostname) && !(location.hostname === 'x.com' && /^\/i\/account_analytics(?:\/|$)/.test(location.pathname))) return '';
    for (const table of document.querySelectorAll('table, [role=table], [role=grid]')) {
        if (!visible(table)) continue;
        const header = Array.from(table.querySelectorAll('thead tr:last-child th, [role=columnheader]')).map(cell => compact(cell.innerText));
        const title = header.findIndex(text => /^(作品(名称|标题|信息)?|笔记(名称|标题|信息)?|视频(名称|标题|信息)?|稿件(标题)?|标题|Post|Title)$/i.test(text));
        const views = header.findIndex(text => /^(播放(量|数|次数)?|阅读(量|数|次数)?|观看(量|数|次数)?|Views|Impressions)$/i.test(text));
        const interactions = header.findIndex(text => /^(互动(量|总量|数|次数)?|Engagements)$/i.test(text));
        if (title < 0 || views < 0) continue;
        const results = [];
        for (const row of table.querySelectorAll('tr, [role=row]')) {
            if (!visible(row)) continue;
            const cells = row.querySelectorAll('td, [role=cell], [role=gridcell]');
            if (!cells[title] || !cells[views]) continue;
            const label = cells[title].innerText.trim().split('\n')[0];
            if (!label) continue;
            results.push([compact(label),compact(cells[views].innerText),cells[interactions] ? compact(cells[interactions].innerText) : ''].join('\t'));
            if (results.length === 100) break;
        }
        if (results.length) return results.join('\n');
    }
    return '';
})()
