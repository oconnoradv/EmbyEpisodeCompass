define(['baseView', 'loading', 'globalize', 'configurationpage?name=EpisodeCompassLocalizationJs',
    'configurationpage?name=EpisodeCompassDeJs', 'configurationpage?name=EpisodeCompassJaJs',
    'emby-input', 'emby-button', 'emby-checkbox', 'emby-scroller', 'emby-linkbutton'],
function (BaseView, loading, globalize, localization, german, japanese) {
    'use strict';

    // Control-panel languages. Catalogs are keyed by the English text; drafted ones carry a notice until reviewed.
    var pageCatalogs = { de: { strings: german, drafted: false }, ja: { strings: japanese, drafted: true } };
    var l10n = localization.createContext({}, 'en');

    function t(text, fields) { return l10n.text(text, fields); }

    // Server text arrives in English; each sentence is translated when the catalog knows it.
    function m(text) {
        if (typeof text !== 'string' || !text) return text;
        return text.replace(/([.!?])\s+(?=[A-Z])/g, '$1\u0000').split('\u0000').map(l10n.message).join(' ');
    }

    var stateLabels = {
        Unknown: 'Unknown',
        Missing: 'Missing episodes',
        UpToDate: 'Up to date',
        Complete: 'Complete',
        NotAired: 'Not yet aired',
        Skipped: 'Skipped'
    };
    var airingLabels = { Continuing: 'Ongoing', Ended: 'Ended', Upcoming: 'Upcoming series', Unknown: 'Airing status unknown' };
    var scanStates = { Completed: 'Completed', Failed: 'Failed', Cancelled: 'Cancelled' };
    var kindLabels = { missing: 'Missing', upcoming: 'Upcoming', continuing: 'Continuing', ended: 'Ended' };
    var badgeKinds = ['missing', 'upcoming', 'continuing', 'ended'];
    var sourceIds = ['Emby', 'Sonarr', 'TvMaze'];
    var sourceNames = { Emby: 'Emby metadata', Sonarr: 'Sonarr', TvMaze: 'TVmaze' };
    var sourceHelp = {
        Emby: 'Missing-episode placeholders that Emby creates from TheTVDB or TheMovieDb. Only as current as Emby\u2019s last metadata refresh, and only in the series\u2019 display order. A series without placeholders moves to the next source.',
        Sonarr: 'Your Sonarr server. Used only when a Sonarr URL is set.',
        TvMaze: 'The public TVmaze service, including DVD and other alternate episode lists.'
    };
    var sourceOnly = { Emby: 'Emby metadata only', Sonarr: 'Sonarr only', TvMaze: 'TVmaze only' };
    // Emby display language codes that share a bundled badge language.
    var badgeAliases = { no: 'nb', nn: 'nb', zh: 'zh-hans', 'zh-cn': 'zh-hans', 'zh-sg': 'zh-hans', 'zh-tw': 'zh-hant',
        'zh-hk': 'zh-hant', 'zh-mo': 'zh-hant', 'pt-pt': 'pt' };

    function url(path) {
        return ApiClient.getUrl('EpisodeCompass/' + path);
    }

    function call(type, path, body) {
        var request = { type: type, url: url(path), dataType: 'json' };
        if (body) {
            request.data = JSON.stringify(body);
            request.contentType = 'application/json';
        }
        return ApiClient.ajax(request);
    }

    function element(tag, className, text) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined && text !== null) node.textContent = text;
        return node;
    }

    function when(value) {
        if (!value) return t('never');
        var date = new Date(value);
        return isNaN(date.getTime()) ? t('unknown') : date.toLocaleString(l10n.locale);
    }

    function languageName(code) {
        try {
            var own = new Intl.DisplayNames([code], { type: 'language' }).of(code);
            var here = new Intl.DisplayNames([l10n.locale], { type: 'language' }).of(code);
            return own === here ? own : own + ' (' + here + ')';
        } catch (error) {
            return code;
        }
    }

    var pageSize = 50;
    var emptyMessages = {
        missing: 'No scanned series are missing aired episodes. Use Show to see other series.',
        upcoming: 'No series have upcoming episodes.',
        unknown: 'No series are unknown or stale.',
        attention: 'No series need attention.',
        complete: 'No series are complete.',
        artwork: 'No series have artwork that cannot show a badge.',
        ignored: 'No series are ignored.',
        all: 'No series have been scanned yet.'
    };

    function isIgnored(view, series) {
        return ((view.data && view.data.Ignored) || []).indexOf(series.ItemId) >= 0;
    }

    function isUncertain(series) {
        return series.State === 'Unknown' || series.Unverified > 0 || isStale(series);
    }

    // Scanned, but the series could not be matched or checked, or its files matched in a way worth a look.
    function needsAttention(series) {
        return !!series.LastAttempt &&
            (series.State === 'Unknown' || series.Unverified > 0 || (series.Attention || []).length > 0);
    }

    function hasUnbadgeableArtwork(series) {
        return (series.UnbadgeableArtwork || []).length > 0;
    }

    function itemLink(itemId) {
        return location.href.split('#')[0] + '#!/item?id=' + encodeURIComponent(itemId) +
            '&serverId=' + encodeURIComponent(ApiClient.serverId());
    }

    function artworkLabel(issue) {
        var thumb = issue.ImageType === 'Thumb';
        if (issue.Season === null || issue.Season === undefined) return thumb ? t('Series thumb') : t('Series poster');
        if (issue.Season === 0) return thumb ? t('Specials thumb') : t('Specials poster');
        return thumb ? t('Season {number} thumb', { number: issue.Season }) : t('Season {number} poster', { number: issue.Season });
    }

    // Images that are not JPEG or PNG are never decoded (CVE-2023-4863), so Emby shows them without a badge.
    // Artwork is only changed by the administrator in Emby.
    function artworkBlock(series) {
        var issues = series.UnbadgeableArtwork || [];
        if (!issues.length) return null;
        var block = element('div', 'ecArtwork');
        block.appendChild(element('div', 'ecNote', t('Some artwork cannot show a badge because it is not a JPEG or PNG image. To show badges, open it in Emby, choose Edit images, replace it with a JPEG or PNG image, then scan this series.')));
        var list = element('ul', 'ecAttention');
        issues.forEach(function (issue) {
            var item = element('li');
            var label = artworkLabel(issue);
            item.appendChild(element('span', '', t('{image}: {format}', { image: label, format: issue.Format }) + ' '));
            item.appendChild(newWindowLink(t('View in Emby'), itemLink(issue.ItemId), series.Name + ' \u2013 ' + label));
            list.appendChild(item);
        });
        block.appendChild(list);
        return block;
    }

    function isStale(series) {
        return !!series.Error || (!!series.LastSuccess && Date.now() - new Date(series.LastSuccess).getTime() > 7 * 86400000);
    }

    function isContinuing(item, airing) {
        return item.Upcoming > 0 || airing === 'Continuing' || airing === 'Upcoming';
    }

    function pills(container, item, state, airing) {
        var tone = state === 'Complete' ? ' ecComplete'
            : (state === 'UpToDate' || state === 'NotAired') && isContinuing(item, airing) ? ' ecUpcoming' : '';
        if (item.Missing > 0) container.appendChild(element('span', 'ecPill ecMissing', '\u26A0 ' + t('{count} missing aired', { count: item.Missing })));
        else container.appendChild(element('span', 'ecPill' + tone, t(stateLabels[state] || state)));
        if (item.Upcoming > 0) container.appendChild(element('span', 'ecPill ecUpcoming', t('{count} upcoming', { count: item.Upcoming })));
        if (item.Unverified > 0) container.appendChild(element('span', 'ecPill ecWarn', t('{count} unverified', { count: item.Unverified })));
        if (item.UnknownDate > 0) container.appendChild(element('span', 'ecPill', t('{count} without air date', { count: item.UnknownDate })));
    }

    function badgeToggle(view, series, season, label) {
        var key = season === null ? series.ItemId : series.ItemId + ':' + season;
        var wrapper = element('label', 'ecToggle');
        var box = element('input');
        box.type = 'checkbox';
        box.checked = (view.data.HiddenBadges || []).indexOf(key) < 0;
        box.disabled = view.locked !== false;
        wrapper.title = box.disabled ? t('Unlock Settings to change.')
            : season === null ? t('Missing and upcoming badges on this series poster')
            : t('Missing and upcoming badges on this season poster');
        box.setAttribute('aria-label', season === null ? t('{label} for {name}', { label: label, name: series.Name })
            : t('{label} for {name}, season {season}', { label: label, name: series.Name, season: season }));
        box.addEventListener('change', function () { view.setBadge(series.ItemId, season, box.checked); });
        wrapper.appendChild(box);
        wrapper.appendChild(element('span', '', label));
        return wrapper;
    }

    // Created as an Emby button so it picks up the theme like the ones in the page markup.
    function themedButton(text) {
        var button = document.createElement('button', { is: 'emby-button' });
        button.setAttribute('is', 'emby-button');
        button.type = 'button';
        button.className = 'raised button-submit emby-button';
        button.textContent = text;
        return button;
    }

    function idText(tvdb, imdb) {
        var ids = [];
        if (tvdb) ids.push('TVDB ' + tvdb);
        if (imdb) ids.push('IMDb ' + imdb);
        return ids.join(', ') || t('none');
    }

    function poster(item) {
        if (!item.ImageUrl) return element('div', 'ecPoster ecNoPoster', t('No image'));
        var image = element('img', 'ecPoster');
        image.loading = 'lazy';
        image.referrerPolicy = 'no-referrer';
        image.alt = t('Poster for {title}', { title: item.Title });
        image.src = item.ImageUrl;
        return image;
    }

    function newWindowLink(text, href, name) {
        var link = element('a', 'button-link', text);
        link.href = href;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        link.setAttribute('aria-label', t('{link}: {name} (opens in a new window)', { link: text, name: name }));
        return link;
    }

    function addSourceLinks(links, view, item, name) {
        var sonarr = ((view.settings && view.settings.SonarrUrl) || '').replace(/\/+$/, '');
        if (item.SonarrSlug && /^https?:\/\//i.test(sonarr))
            links.appendChild(newWindowLink(t('View in Sonarr'), sonarr + '/series/' + encodeURIComponent(item.SonarrSlug), name));
        if (item.SourceUrl && /^https:\/\/www\.tvmaze\.com\//.test(item.SourceUrl))
            links.appendChild(newWindowLink(t('View in TVmaze'), item.SourceUrl, name));
    }

    // tvMazeId is set for a show looked up by hand; choosing it pins that show instead of writing IDs to Emby.
    function matchRow(view, series, current, item, tvMazeId) {
        var row = element('div', 'ecMatch');
        row.appendChild(poster(item));
        var text = element('div', 'ecMatchText');
        text.appendChild(element('div', 'ecName', item.Title + (item.Year ? ' (' + item.Year + ')' : '')));
        text.appendChild(element('div', '', tvMazeId ? t('TVmaze show ID {id}', { id: tvMazeId })
            : t('From {source}: {ids}', { source: item.Source, ids: idText(item.Tvdb, item.Imdb) })));
        if (!tvMazeId && (current.CurrentTvdb || current.CurrentImdb))
            text.appendChild(element('div', '', t('Emby now has: {ids}', { ids: idText(current.CurrentTvdb, current.CurrentImdb) })));
        var links = element('div', 'ecLinks');
        addSourceLinks(links, view, item, item.Title);
        text.appendChild(links);
        var use = themedButton(tvMazeId ? t('Match to TVmaze show {id}', { id: tvMazeId })
            : t('Save {source}\u2019s {ids} to Emby', { source: item.Source, ids: idText(item.Tvdb, item.Imdb) }));
        use.setAttribute('aria-label', t('{action}: {title}, for {name}', { action: use.textContent, title: item.Title, name: series.Name }));
        use.addEventListener('click', function () {
            if (tvMazeId) view.confirmPin(series, item, tvMazeId);
            else view.confirmApply(series, current, item);
        });
        text.appendChild(use);
        row.appendChild(text);
        return row;
    }

    function manualEntry(view, series) {
        var block = element('div', 'ecManual');
        var label = element('label', 'ecField');
        label.appendChild(element('span', '', t('Or enter a TVmaze show ID or page address')));
        var input = element('input');
        input.type = 'text';
        input.maxLength = 200;
        input.value = view.manualText[series.ItemId] || '';
        input.dataset.manual = series.ItemId;
        input.addEventListener('input', function () { view.manualText[series.ItemId] = input.value; });
        input.addEventListener('keydown', function (e) {
            if (e.key === 'Enter') view.lookUp(series.ItemId);
        });
        label.appendChild(input);
        block.appendChild(label);
        var button = themedButton(t('Look up'));
        button.setAttribute('aria-label', t('Look up the TVmaze show for {name}', { name: series.Name }));
        button.addEventListener('click', function () { view.lookUp(series.ItemId); });
        block.appendChild(button);
        var state = view.manual[series.ItemId];
        if (state) {
            if (state.loading) block.appendChild(element('div', 'ecNote', state.loading));
            else if (!state.Success) block.appendChild(element('div', 'ecNote', m(state.Message)));
            else block.appendChild(matchRow(view, series, {}, state.Items[0], state.tvMazeId));
        }
        return block;
    }

    function suggestionBlock(view, series) {
        var block = element('div', 'ecSuggest');
        var state = view.suggestions[series.ItemId];
        if (!state) {
            var button = themedButton(t('Suggest an ID'));
            button.addEventListener('click', function () { view.suggest(series.ItemId); });
            block.appendChild(button);
        } else if (state.loading) {
            block.textContent = state.loading;
        } else if (state.applied) {
            block.textContent = m(state.applied);
        } else {
            if (!state.Success) block.appendChild(element('div', '', m(state.Message)));
            else if (!state.Items.length) block.appendChild(element('div', '', t('No match found that would change the ID.')));
            else {
                block.appendChild(element('div', '', t('Possible matches. Check the picture and title before saving an ID.')));
                state.Items.forEach(function (item) { block.appendChild(matchRow(view, series, state, item)); });
            }
            block.appendChild(manualEntry(view, series));
        }
        return block;
    }

    function seasonRow(view, series, season) {
        var row = element('div', 'ecSeason');
        row.appendChild(element('span', '', season.Number === 0 ? t('Specials') : t('Season {number}', { number: season.Number })));
        pills(row, season, season.State, series.Airing);
        row.appendChild(element('span', 'ecNote', t('{count} available', { count: season.Available })));
        if (season.MissingEpisodes && season.MissingEpisodes.length)
            row.appendChild(element('span', 'ecNote', t('Missing: {episodes}', {
                episodes: season.MissingEpisodes.map(function (n) { return 'E' + n; }).join(', ')
            })));
        if (season.Accepted) row.appendChild(element('span', 'ecNote', t('{count} accepted', { count: season.Accepted })));
        if (season.Note) row.appendChild(element('span', 'ecNote', m(season.Note)));
        row.appendChild(badgeToggle(view, series, season.Number, t('Poster badge')));
        return row;
    }

    // Which episode list the series was compared with, and how to change it.
    function episodeListBlock(view, series) {
        var choice = series.EpisodeList;
        var pinned = (view.data.EpisodeLists || {})[series.ItemId];
        if (!choice && pinned === undefined && series.DisplayOrder !== 'Dvd') return null;
        var block = element('div', 'ecEpisodeList');
        if (choice) {
            var mode = choice.Pinned ? t('chosen by you') : choice.Automatic ? t('automatic') : t('aired order kept');
            var name = choice.ListId ? m(choice.Name) : t('{source} aired order', { source: series.Source || 'TVmaze' });
            var text = t('Episode list: {name}, {mode}', { name: name, mode: mode });
            if (choice.Checked > 0)
                text += t(', {confirmed} of {checked} files confirmed by title or air date',
                    { confirmed: choice.Confirmed, checked: choice.Checked });
            block.appendChild(element('div', 'ecNote', text + '.'));
            if (choice.Change) block.appendChild(element('div', 'ecNote', m(choice.Change)));
        }
        var row = element('div', 'ecRow');
        if (choice && choice.SuggestedListId && !choice.Pinned) {
            row.appendChild(element('span', 'ecNote', t('{name} fits better: {confirmed} of {checked} files confirmed.', {
                name: m(choice.SuggestedName), confirmed: choice.SuggestedConfirmed, checked: choice.SuggestedChecked
            })));
            var use = themedButton(t('Use this list'));
            use.setAttribute('aria-label', t('Use {list} for {name}', { list: m(choice.SuggestedName), name: series.Name }));
            use.disabled = view.scanRunning;
            use.addEventListener('click', function () { view.setEpisodeList(series.ItemId, choice.SuggestedListId); });
            row.appendChild(use);
        }
        var label = element('label', 'ecField ecListPick');
        label.appendChild(element('span', '', t('Episode list')));
        var select = element('select');
        var options = [['auto', t('Choose automatically')], ['0', t('Aired order')]];
        if (choice && choice.ListId) options.push([String(choice.ListId), m(choice.Name)]);
        if (choice && choice.SuggestedListId) options.push([String(choice.SuggestedListId), m(choice.SuggestedName)]);
        if (pinned && !options.some(function (o) { return o[0] === String(pinned); }))
            options.push([String(pinned), t('TVmaze list {id}', { id: pinned })]);
        options.forEach(function (o) {
            var option = element('option', '', o[1]);
            option.value = o[0];
            select.appendChild(option);
        });
        select.value = pinned === undefined ? 'auto' : String(pinned);
        select.disabled = view.scanRunning;
        select.setAttribute('aria-label', t('Episode list for {name}', { name: series.Name }));
        select.addEventListener('change', function () {
            view.setEpisodeList(series.ItemId, select.value === 'auto' ? null : Number(select.value));
        });
        label.appendChild(select);
        row.appendChild(label);
        block.appendChild(row);
        return block;
    }

    // Which source the series uses: the source order, or one source chosen for this series.
    function sourceBlock(view, series) {
        var forced = (view.data.SeriesSources || {})[series.ItemId];
        var matched = (view.data.TvMazeIds || {})[series.ItemId];
        var current = matched ? 'TvMaze' : forced || 'auto';
        var summary = current === 'auto' ? t('Automatic (source order)') : t(sourceOnly[current]);
        var block = foldout(view, series.ItemId + ':source', t('Episode source: {choice}', { choice: summary }));
        block.classList.add('ecEpisodeList');
        var row = element('div', 'ecRow');
        var label = element('label', 'ecField ecListPick');
        label.appendChild(element('span', '', t('Episode source')));
        var select = element('select');
        var choices = ['auto', 'Emby', 'Sonarr', 'TvMaze'].filter(function (id) {
            return id !== 'Sonarr' || (view.settings && view.settings.SonarrUrl) || current === 'Sonarr';
        });
        choices.forEach(function (id) {
            var option = element('option', '', id === 'auto' ? t('Automatic (source order)') : t(sourceOnly[id]));
            option.value = id;
            select.appendChild(option);
        });
        select.value = current;
        var locked = view.locked !== false;
        select.disabled = locked || view.scanRunning || !!matched;
        select.title = matched ? t('Matched by hand to TVmaze. Remove the TVmaze match to choose another source.')
            : locked ? t('Unlock Settings to change.') : '';
        select.setAttribute('aria-label', t('Episode source for {name}', { name: series.Name }));
        select.addEventListener('change', function () {
            view.setSeriesSource(series.ItemId, select.value === 'auto' ? null : select.value);
        });
        label.appendChild(select);
        row.appendChild(label);
        block.appendChild(row);
        block.appendChild(element('div', 'ecNote', t('A series with one source never moves to another source; it stays Unknown when that source has nothing for it.')));
        return block;
    }

    // Every source, in the saved order, with the ones turned off after the ones turned on.
    function draftSources(order) {
        var on = order.filter(function (id) { return sourceIds.indexOf(id) >= 0; });
        return on.map(function (id) { return { id: id, on: true }; }).concat(sourceIds.filter(function (id) {
            return on.indexOf(id) < 0;
        }).map(function (id) { return { id: id, on: false }; }));
    }

    function sourceText(order) {
        return order.map(function (id) { return t(sourceNames[id] || id); }).join(' \u2192 ');
    }

    function gapLabel(gap) {
        return t('S{season}E{number}', { season: gap.Season, number: gap.Number }) + (gap.Title ? ' \u2013 ' + gap.Title : '');
    }

    function foldout(view, key, title) {
        var details = element('details');
        details.open = !!view.openDetails[key];
        details.addEventListener('toggle', function () { view.openDetails[key] = details.open; });
        details.appendChild(element('summary', '', title));
        return details;
    }

    // Known gaps: accepted episodes count as neither missing nor in badges, but the series is still scanned.
    function gapsBlock(view, series) {
        var gaps = series.Gaps || [], accepted = series.AcceptedGaps || [];
        if (!gaps.length && !accepted.length) return null;
        var locked = view.locked !== false;
        var block = element('div', 'ecGaps');
        function guard(button) {
            button.disabled = locked || view.scanRunning;
            button.title = locked ? t('Unlock Settings to change.') : '';
            return button;
        }
        if (accepted.length) {
            var done = foldout(view, series.ItemId + ':accepted', t('{count} accepted gap(s)', { count: accepted.length }));
            accepted.forEach(function (gap) {
                var row = element('div', 'ecRow');
                row.appendChild(element('span', '', gapLabel(gap)));
                var undo = guard(themedButton(t('Undo')));
                undo.setAttribute('aria-label', t('Stop accepting {episode} for {name}', { episode: gapLabel(gap), name: series.Name }));
                undo.addEventListener('click', function () { view.acceptGaps(series.ItemId, false, [gap.Key]); });
                row.appendChild(undo);
                done.appendChild(row);
            });
            var undoAll = guard(themedButton(t('Undo all')));
            undoAll.setAttribute('aria-label', t('Stop accepting all gaps for {name}', { name: series.Name }));
            undoAll.addEventListener('click', function () { view.acceptGaps(series.ItemId, false, null); });
            done.appendChild(undoAll);
            block.appendChild(done);
        }
        if (gaps.length) {
            var pick = foldout(view, series.ItemId + ':gaps', t('Accept these gaps'));
            pick.appendChild(element('div', 'ecNote', t('Accepted episodes no longer count as missing or appear in badges. The series is still scanned, and newly aired episodes are still reported.')));
            var boxes = gaps.map(function (gap) {
                var label = element('label', 'ecToggle ecGap');
                var box = element('input');
                box.type = 'checkbox';
                box.value = gap.Key;
                box.disabled = locked || view.scanRunning;
                label.appendChild(box);
                label.appendChild(element('span', '', gapLabel(gap)));
                pick.appendChild(label);
                return box;
            });
            var actions = element('div', 'ecRow');
            var all = guard(themedButton(t('Accept all {count}', { count: gaps.length })));
            all.setAttribute('aria-label', t('Accept all {count} gaps for {name}', { count: gaps.length, name: series.Name }));
            all.addEventListener('click', function () {
                view.acceptGaps(series.ItemId, true, gaps.map(function (gap) { return gap.Key; }));
            });
            var some = guard(themedButton(t('Accept selected')));
            some.addEventListener('click', function () {
                var keys = boxes.filter(function (box) { return box.checked; }).map(function (box) { return box.value; });
                if (!keys.length) return view.notify(t('Select the episodes to accept first.'), 'gaps');
                view.acceptGaps(series.ItemId, true, keys);
            });
            actions.appendChild(all);
            actions.appendChild(some);
            pick.appendChild(actions);
            block.appendChild(pick);
        }
        return block;
    }

    // Ignored series keep the colour of their last result, with a dashed outline.
    function cardTone(view, series) {
        return categoryTone(series) + (isIgnored(view, series) ? ' ecToneIgnored' : '');
    }

    function categoryTone(series) {
        if (series.State === 'Unknown') return ' ecToneUnknown';
        if (series.Airing === 'Ended' && series.Missing > 0) return ' ecToneMissing';
        if (needsAttention(series)) return ' ecToneAttention';
        if (isContinuing(series, series.Airing)) return ' ecToneContinuing';
        return series.State === 'Complete' ? ' ecToneComplete' : '';
    }

    function seriesCard(view, series, open) {
        var ignored = isIgnored(view, series);
        var card = element('div', 'ecCard' + cardTone(view, series));
        var row = element('div', 'ecRow');
        row.appendChild(element('span', 'ecName', series.Name));
        if (ignored) row.appendChild(element('span', 'ecPill', t('Ignored')));
        else {
            pills(row, series, series.State, series.Airing);
            if (isStale(series)) row.appendChild(element('span', 'ecPill ecWarn', t('Stale')));
            if (series.LastAttempt) row.appendChild(badgeToggle(view, series, null, t('Series poster badge')));
            var button = themedButton(t('Scan'));
            button.setAttribute('aria-label', t('Scan {name}', { name: series.Name }));
            button.addEventListener('click', function () { view.start('Scan/' + encodeURIComponent(series.ItemId)); });
            row.appendChild(button);
        }
        var ignore = themedButton(ignored ? t('Restore') : t('Ignore'));
        ignore.setAttribute('aria-label', ignored ? t('Restore {name}', { name: series.Name }) : t('Ignore {name}', { name: series.Name }));
        ignore.disabled = view.locked !== false;
        ignore.title = ignore.disabled ? t('Unlock Settings to change.') : '';
        ignore.addEventListener('click', function () { view.confirmIgnore(series, !ignored); });
        row.appendChild(ignore);
        card.appendChild(row);

        if (ignored) {
            card.appendChild(element('div', 'ecNote',
                t('Ignored: not scanned and no poster badges. This also covers copies in other libraries that share its TVDB or IMDb ID.')));
            return card;
        }

        var details = [];
        if (series.Source) details.push(t(airingLabels[series.Airing] || series.Airing), t('Source: {source}', { source: series.Source }));
        if (series.LastSuccess) details.push(t('Checked {when}', { when: when(series.LastSuccess) }));
        card.appendChild(element('div', 'ecNote', details.join(' \u00B7 ')));
        var links = element('div', 'ecLinks');
        links.appendChild(newWindowLink(t('View in Emby'), itemLink(series.ItemId), series.Name));
        addSourceLinks(links, view, series, series.Name);
        card.appendChild(links);
        var pinned = (view.data.TvMazeIds || {})[series.ItemId];
        if (pinned) {
            var pinRow = element('div', 'ecRow');
            pinRow.appendChild(element('span', 'ecNote', t('Matched by hand to TVmaze show {id}.', { id: pinned })));
            var remove = themedButton(t('Remove TVmaze match'));
            remove.setAttribute('aria-label', t('Remove TVmaze match for {name}', { name: series.Name }));
            remove.addEventListener('click', function () { view.saveTvMazeId(series.ItemId, null); });
            pinRow.appendChild(remove);
            card.appendChild(pinRow);
        }
        var list = episodeListBlock(view, series);
        if (list) card.appendChild(list);
        if (series.LastAttempt || (view.data.SeriesSources || {})[series.ItemId]) card.appendChild(sourceBlock(view, series));
        if (series.Message) card.appendChild(element('div', 'ecNote', m(series.Message)));
        if (series.Error)
            card.appendChild(element('div', 'ecNote', t('Last refresh failed {when}: {error}', { when: when(series.LastAttempt), error: m(series.Error) })));
        if ((series.Attention || []).length) {
            var reasons = element('ul', 'ecAttention');
            series.Attention.forEach(function (reason) { reasons.appendChild(element('li', '', m(reason))); });
            card.appendChild(reasons);
        }
        if ((series.Notes || []).length) {
            var info = element('ul', 'ecAttention ecInfo');
            series.Notes.forEach(function (note) { info.appendChild(element('li', '', m(note))); });
            card.appendChild(info);
        }
        if (needsAttention(series)) {
            if (!series.Message && !series.Error && !(series.Attention || []).length)
                card.appendChild(element('div', 'ecNote', t('No reason recorded; scan this series to get one.')));
            if (!series.Source || series.State === 'Unknown') card.appendChild(suggestionBlock(view, series));
        }

        var gapBlock = gapsBlock(view, series);
        if (gapBlock) card.appendChild(gapBlock);
        var artwork = artworkBlock(series);
        if (artwork) card.appendChild(artwork);

        if (series.Seasons && series.Seasons.length) {
            var seasons = element('details', 'ecSeasons');
            seasons.open = open;
            seasons.dataset.id = series.ItemId;
            seasons.appendChild(element('summary', '', t('Seasons')));
            series.Seasons.forEach(function (season) { seasons.appendChild(seasonRow(view, series, season)); });
            card.appendChild(seasons);
        }
        return card;
    }

    // Badge words for languages without built-in lettering are drawn here with the browser's own fonts and sent as
    // raw grayscale coverage, so the server never decodes an uploaded image. Rows span 9 badge units: 1.5 above
    // capitals, 6 for capitals, 1.5 below the baseline.
    var wordHeight = 64, wordMaxWidth = 640;
    var wordFonts = '"Segoe UI", "Noto Sans", system-ui, -apple-system, "Helvetica Neue", Arial, sans-serif';
    var rightToLeftText = /[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF]/;
    // Combining marks and joiners draw nothing alone, so they are not checked for a missing glyph.
    var marks = /[\u0300-\u036F\u0591-\u05C7\u0610-\u061A\u064B-\u065F\u0670\u06D6-\u06ED\u0900-\u0903\u093A-\u094F\u0951-\u0957\u0962\u0963\u0E31\u0E34-\u0E3A\u0E47-\u0E4E\u200C\u200D\s]/;

    function glyphPrint(character) {
        var canvas = document.createElement('canvas');
        canvas.width = 48;
        canvas.height = 48;
        var context = canvas.getContext('2d');
        context.font = 'bold 32px ' + wordFonts;
        context.fillStyle = '#fff';
        context.fillText(character, 8, 38);
        var data = context.getImageData(0, 0, 48, 48).data;
        var print = '';
        for (var i = 3; i < data.length; i += 16) print += data[i] > 127 ? '1' : '0';
        return print;
    }

    // Returns { word } or { problem }. A character the browser cannot draw shows as blank or as the same box as a
    // character no font has, so such words are refused rather than saved as boxes.
    function drawWord(text, rightToLeft) {
        text = (text || '').trim();
        if (!text) return { problem: t('The word is empty.') };
        if (text.length > 40) return { problem: t('The word is too long.') };
        var blank = glyphPrint(' ');
        var missing = [glyphPrint('\uFFFF'), glyphPrint('\uDB3F\uDFFD')];
        var chars = Array.from ? Array.from(text) : text.split('');
        for (var c = 0; c < chars.length; c++) {
            if (marks.test(chars[c])) continue;
            var print = glyphPrint(chars[c]);
            if (print === blank || missing.indexOf(print) >= 0)
                return { problem: t('This browser has no font for \u201C{character}\u201D. Open this page in a browser or on a device that shows the word correctly.', { character: chars[c] }) };
        }
        var canvas = document.createElement('canvas');
        canvas.width = wordMaxWidth + 64;
        canvas.height = wordHeight;
        var context = canvas.getContext('2d');
        var baseline = wordHeight * 7.5 / 9;
        context.font = 'bold 100px ' + wordFonts;
        var cap = context.measureText('H').actualBoundingBoxAscent || 72;
        var size = 100 * (wordHeight * 6 / 9) / cap;
        context.direction = rightToLeft ? 'rtl' : 'ltr';
        context.textAlign = 'left';
        context.textBaseline = 'alphabetic';
        context.font = 'bold ' + size + 'px ' + wordFonts;
        var metrics = context.measureText(text);
        var fit = Math.min(1, baseline / Math.max(metrics.actualBoundingBoxAscent, 1),
            (wordHeight - baseline) / Math.max(metrics.actualBoundingBoxDescent, 0.01),
            (wordMaxWidth - 4) / Math.max(metrics.actualBoundingBoxLeft + metrics.actualBoundingBoxRight, 1));
        if (fit < 1) {
            context.font = 'bold ' + size * fit + 'px ' + wordFonts;
            metrics = context.measureText(text);
        }
        context.fillStyle = '#fff';
        context.fillText(text, 2 + metrics.actualBoundingBoxLeft, baseline);
        var width = Math.min(wordMaxWidth, Math.ceil(metrics.actualBoundingBoxLeft + metrics.actualBoundingBoxRight) + 4);
        var data = context.getImageData(0, 0, width, wordHeight).data;
        var coverage = new Uint8Array(width * wordHeight);
        var used = 0;
        for (var i = 0; i < coverage.length; i++) {
            coverage[i] = data[i * 4 + 3];
            if (coverage[i] && i % width >= used) used = i % width + 1;
        }
        if (!used) return { problem: t('The word could not be drawn.') };
        var cropped = new Uint8Array(used * wordHeight);
        for (var y = 0; y < wordHeight; y++) cropped.set(coverage.subarray(y * width, y * width + used), y * used);
        var binary = '';
        for (var j = 0; j < cropped.length; j += 8192) binary += String.fromCharCode.apply(null, cropped.subarray(j, j + 8192));
        return { word: { Text: text, Width: used, Pixels: btoa(binary), RightToLeft: !!rightToLeft } };
    }

    function View(view) {
        BaseView.apply(this, arguments);
        var self = this;
        this.data = null;
        this.lastRender = '';
        this.limit = pageSize;
        this.locked = undefined;
        this.lockChanging = false;
        this.lockGeneration = 0;
        this.scanRunning = false;
        this.suggestions = {};
        this.manual = {};
        this.manualText = {};
        this.openDetails = {};
        this.groupOpen = {};
        this.sourceDraft = [];
        this.localize();

        view.querySelector('#ecLock').addEventListener('change', function () { self.changeLock(this.checked); });

        function restart() {
            self.limit = pageSize;
            self.render(true);
        }

        view.querySelector('#ecScanAll').addEventListener('click', function () { self.start('Scan'); });
        view.querySelector('#ecCancel').addEventListener('click', function () {
            call('POST', 'Cancel').then(function () { self.refresh(); }, function () { self.showError(t('Cancel failed.')); });
        });
        view.querySelector('#ecFilter').addEventListener('change', restart);
        view.querySelector('#ecSearch').addEventListener('input', restart);
        view.querySelector('#ecMore').addEventListener('click', function () {
            self.limit += pageSize;
            self.render(true);
        });
        view.querySelector('#ecSettings').addEventListener('submit', function (e) {
            e.preventDefault();
            self.save();
            return false;
        });
        view.querySelector('#ecTest').addEventListener('click', function () { self.test(); });
        view.querySelector('#ecSourceReset').addEventListener('click', function () {
            self.sourceDraft = draftSources((self.settings || {}).DefaultSourceOrder || []);
            self.renderSources();
        });
        view.querySelectorAll('.ecGroup').forEach(function (group) {
            group.addEventListener('toggle', function () { self.groupOpen[group.id] = group.open; });
        });
        view.querySelectorAll('#ecSettings input[type="checkbox"], #ecBadgeLanguage').forEach(function (input) {
            input.addEventListener('change', function () { self.renderGroupStates(); });
        });
        view.querySelector('#ecBadgeLanguage').addEventListener('change', function () { self.renderBadgeLanguage(); });
        view.querySelectorAll('.ecReportCorrection').forEach(function (link) {
            link.addEventListener('click', function (e) {
                e.preventDefault();
                var support = view.querySelector('#ecSupport');
                support.open = true;
                support.scrollIntoView();
                self.openReport(false);
            });
        });

        view.querySelector('#ecReportBug').addEventListener('click', function () { self.openReport(false); });
        view.querySelector('#ecReportIdea').addEventListener('click', function () { self.openReport(true); });
        view.querySelector('#ecReportText').addEventListener('input', function () { self.updateReport(400); });
        view.querySelector('#ecReportReviewed').addEventListener('change', function () { self.renderReportLink(); });
        view.querySelector('#ecReportClose').addEventListener('click', function () { view.querySelector('#ecReportDialog').close(); });
        view.querySelector('#ecApplyCancel').addEventListener('click', function () { view.querySelector('#ecApplyDialog').close(); });
        view.querySelector('#ecApplyConfirm').addEventListener('click', function () { self.applyId(); });
    }

    Object.assign(View.prototype, BaseView.prototype);

    // English, German or Japanese, following the administrator's Emby display language.
    View.prototype.localize = function () {
        var view = this.view;
        var locale = localization.currentLocale(globalize);
        var page = localization.resolveLocale(locale, ['en', 'de', 'ja']);
        var catalog = pageCatalogs[page];
        var notice = view.querySelector('#ecLanguageNotice');
        try {
            l10n = localization.createContext(catalog ? catalog.strings : {}, catalog ? locale : 'en');
        } catch (error) {
            console.error('EpisodeCompass could not load its translation; using English.', error);
            l10n = localization.createContext({}, 'en');
            catalog = null;
        }
        l10n.renderStatic(view);
        // Emby inputs copy their label attribute into a label element when they are created.
        view.querySelectorAll('input[is="emby-input"][label]').forEach(function (input) {
            var label = input.parentNode.querySelector('.inputLabel');
            if (label) label.textContent = input.getAttribute('label');
        });
        notice.textContent = '';
        if (catalog && catalog.drafted) {
            notice.appendChild(element('strong', '', t('AI-drafted') + ' '));
            notice.appendChild(document.createTextNode(t('This translation has not been checked by a native speaker yet.') + ' '));
            var link = element('a', 'button-link', t('Report a correction'));
            link.href = '#';
            var self = this;
            link.addEventListener('click', function (e) {
                e.preventDefault();
                var support = view.querySelector('#ecSupport');
                support.open = true;
                support.scrollIntoView();
                self.openReport(false);
            });
            notice.appendChild(link);
        } else if (!catalog && !/^en(?:-|$)/.test(locale)) {
            notice.textContent = localization.missingTranslationNotice(locale, 'EpisodeCompass');
        }
        notice.hidden = !notice.textContent;
        this.adminLocale = locale;
    };

    View.prototype.openReport = function (enhancement) {
        var view = this.view;
        this.enhancement = enhancement;
        view.querySelector('#ecReportTitle').textContent = enhancement ? t('Request an enhancement') : t('Report a problem');
        view.querySelector('#ecReportHelp').textContent = t('Nothing is sent until you submit the issue on GitHub.') + ' ' +
            (enhancement ? t('Version numbers are included.')
                : t('Version numbers, scan counts and the plugin\u2019s recent log lines are included. Series names, addresses, paths and keys are removed from them.')) +
            ' ' + t('Do not type private information.');
        view.querySelector('#ecReportLabel').textContent = enhancement ? t('What would you like?') : t('What happened?');
        view.querySelector('#ecReportText').value = '';
        view.querySelector('#ecReportDialog').showModal();
        this.updateReport(0);
    };

    // The server builds and redacts the draft, so the preview is exactly what the link carries.
    View.prototype.updateReport = function (delay) {
        var self = this;
        var view = this.view;
        var generation = this.reportGeneration = (this.reportGeneration || 0) + 1;
        this.draft = null;
        view.querySelector('#ecReportReviewed').checked = false;
        this.renderReportLink();
        clearTimeout(this.reportTimer);
        this.reportTimer = setTimeout(function () {
            call('POST', 'IssueDraft', {
                Enhancement: self.enhancement,
                Description: view.querySelector('#ecReportText').value
            }).then(function (draft) {
                if (generation !== self.reportGeneration) return;
                self.draft = draft;
                view.querySelector('#ecReportPreview').value = draft.Title + '\n\n' + draft.Body;
                self.renderReportLink();
            }, function () {
                if (generation !== self.reportGeneration) return;
                view.querySelector('#ecReportPreview').value = '';
                view.querySelector('#ecReportState').textContent = t('The issue text could not be prepared.');
            });
        }, delay);
    };

    View.prototype.renderReportLink = function () {
        var view = this.view;
        var described = !!view.querySelector('#ecReportText').value.trim();
        var reviewed = view.querySelector('#ecReportReviewed');
        var ready = !!this.draft && described && reviewed.checked;
        reviewed.disabled = !this.draft || !described;
        var link = view.querySelector('#ecReportOpen');
        link.classList.toggle('hide', !ready);
        if (ready) link.href = this.draft.Url;
        else link.removeAttribute('href');
        view.querySelector('#ecReportState').textContent = !described ? t('Describe it first.')
            : !this.draft ? t('Preparing...') : ready ? '' : t('Check the box after reviewing to open the issue.');
    };

    View.prototype.onResume = function () {
        BaseView.prototype.onResume.apply(this, arguments);
        this.active = true;
        this.scanLevel = undefined;
        this.clearNotice();
        this.watchPinned();
        var self = this;
        this.loadSettings().then(function () { self.refresh(); });
    };

    View.prototype.onPause = function () {
        this.active = false;
        clearTimeout(this.timer);
        clearTimeout(this.reportTimer);
        clearTimeout(this.previewTimer);
        var dialog = this.view.querySelector('#ecReportDialog');
        if (dialog.open) dialog.close();
        var apply = this.view.querySelector('#ecApplyDialog');
        if (apply.open) apply.close();
        if (this.headerObserver) this.headerObserver.disconnect();
        if (this.appBarObserver) this.appBarObserver.disconnect();
        window.removeEventListener('resize', this.pinResize);
        if (BaseView.prototype.onPause) BaseView.prototype.onPause.apply(this, arguments);
    };

    // One message at a time beside the lock switch; source says what may clear it.
    View.prototype.notify = function (text, source, level) {
        this.notice = text ? { text: text, source: source, level: level || 'warning' } : null;
        this.renderNotice();
    };

    View.prototype.clearNotice = function (source) {
        if (this.notice && (!source || this.notice.source === source)) this.notify('');
    };

    View.prototype.renderNotice = function () {
        var node = this.view.querySelector('#ecNotice');
        var text = this.notice ? this.notice.text
            : this.scanRunning ? t('Settings cannot be changed while a scan is running.') : '';
        var level = this.notice ? this.notice.level : 'warning';
        node.hidden = !text;
        node.dataset.level = level;
        // Unchanged text is left alone so screen readers do not announce it again on every refresh.
        if (node.textContent !== text) node.textContent = text;
    };

    View.prototype.showError = function (message) {
        this.notify(m(message), 'error');
    };

    View.prototype.loadSettings = function () {
        var self = this;
        this.settingsLevel = undefined;
        // Like the other plugin panels, settings start locked, except until they are first saved.
        return call('GET', 'Settings').then(function (s) {
            return self.changeLock(!!s.ReviewedRevision).then(function () {
                s.Locked = self.locked;
                self.showSettings(s);
            });
        }, function () {
            self.settings = undefined;
            self.setPanel('error', t('Settings could not be loaded. Unlock and save them again.'));
            return self.changeLock(true);
        });
    };

    // Keeps the lock switch visible below Emby's app bar; the logo header scrolls away.
    View.prototype.watchPinned = function () {
        var view = this.view;
        var pinned = view.querySelector('#ecPinned');
        var slider = view.querySelector('.scrollSlider');
        var header = document.querySelector('.skinHeader');
        if (header && typeof MutationObserver === 'function') {
            this.appBarObserver = new MutationObserver(function () { self.pinResize(); });
            this.appBarObserver.observe(header, { attributes: true, attributeFilter: ['class'] });
        }
        var self = this;
        this.pinResize = function () {
            // Emby slides its app bar away while scrolling down; the lock row then pins to the very top.
            var hidden = header && header.classList.contains('headroom-hidden');
            var top = hidden ? 0 : parseFloat(getComputedStyle(slider).paddingTop) || 0;
            view.style.setProperty('--ec-pin-top', top + 'px');
            // A lock row that would cover most of a short screen scrolls with the page instead.
            var height = pinned.getBoundingClientRect().height;
            var pin = height > 0 && height <= (document.documentElement.clientHeight - top) * .5;
            pinned.dataset.pinned = String(pin);
            // The series heading pins just below the lock row.
            view.style.setProperty('--ec-pin-height', (pin ? height : 0) + 'px');
        };
        window.addEventListener('resize', this.pinResize);
        if (typeof ResizeObserver === 'function') {
            this.headerObserver = new ResizeObserver(this.pinResize);
            this.headerObserver.observe(pinned);
        }
        this.pinResize();
    };

    View.prototype.renderLock = function () {
        var view = this.view;
        var toggle = view.querySelector('#ecLock');
        var known = this.locked !== undefined;
        toggle.checked = this.locked !== false;
        toggle.disabled = !known || this.lockChanging || this.scanRunning;
        var state = view.querySelector('#ecLockState');
        state.textContent = !known || this.lockChanging ? t('Checking') : this.locked ? t('Locked') : t('Unlocked');
        state.dataset.lockState = !known || this.lockChanging ? '' : this.locked ? 'locked' : 'unlocked';
        view.querySelector('#ecFields').disabled = this.locked !== false || this.lockChanging;
        view.querySelector('#ecTest').disabled = this.locked !== false || this.lockChanging;
        if (this.locked === false) this.clearNotice('lock');
        this.renderNotice();
        this.render(false);
    };

    View.prototype.setBadge = function (seriesId, season, show) {
        var self = this;
        this.clearNotice();
        var failed = function (message) {
            self.showError(message);
            self.render(true);
        };
        call('POST', 'Badge', { SeriesId: seriesId, Season: season, Show: show }).then(function (result) {
            if (!result.Success) return failed(result.Message);
            self.refresh();
        }, function () { failed(t('The badge setting was not saved.')); });
    };

    View.prototype.setEpisodeList = function (seriesId, listId) {
        var self = this;
        this.clearNotice();
        call('POST', 'EpisodeList', { SeriesId: seriesId, ListId: listId }).then(function (result) {
            if (!result.Success) {
                self.showError(result.Message);
                return self.render(true);
            }
            self.scanRunning = true;
            self.notify(m(result.Message), 'apply', 'success');
            self.refresh();
        }, function () {
            self.showError(t('The episode list was not changed.'));
            self.render(true);
        });
    };

    View.prototype.acceptGaps = function (seriesId, accept, keys) {
        var self = this;
        this.clearNotice();
        call('POST', 'AcceptGaps', { SeriesId: seriesId, Accept: accept, Keys: keys }).then(function (result) {
            if (!result.Success) return self.showError(result.Message);
            self.scanRunning = true;
            self.notify(m(result.Message), 'apply', 'success');
            self.refresh();
        }, function () { self.showError(t('The accepted gaps were not changed.')); });
    };

    View.prototype.confirmIgnore = function (series, ignore) {
        this.pendingApply = {
            seriesId: series.ItemId, path: 'Ignore', simple: true,
            request: { SeriesId: series.ItemId, Ignored: ignore }
        };
        if (ignore)
            this.showConfirm(t('Ignore this series?'), series.Name,
                t('It is left out of scans and its poster badges are removed. This also covers copies in other libraries that share its TVDB or IMDb ID. You can restore it later from the Ignored view.'),
                t('Ignore'));
        else
            this.showConfirm(t('Restore this series?'), series.Name, t('It is scanned again and can show poster badges.'), t('Restore'));
    };

    View.prototype.suggest = function (seriesId) {
        var self = this;
        var done = function (result) {
            self.suggestions[seriesId] = result;
            self.render(false);
        };
        done({ loading: t('Looking for suggestions...') });
        call('GET', 'Suggestions/' + encodeURIComponent(seriesId)).then(done, function () {
            done({ Success: false, Message: t('Suggestions could not be loaded.') });
        });
    };

    View.prototype.confirmApply = function (series, current, item) {
        // Matches the server: an old ID that conflicts with the chosen match is removed, not kept.
        var conflict = (item.Tvdb && current.CurrentTvdb && String(item.Tvdb) !== String(current.CurrentTvdb)) ||
            (item.Imdb && current.CurrentImdb && item.Imdb.toLowerCase() !== current.CurrentImdb.toLowerCase());
        var tvdb = item.NewTvdb || (conflict ? null : current.CurrentTvdb);
        var imdb = item.NewImdb || (conflict ? null : current.CurrentImdb);
        this.pendingApply = {
            seriesId: series.ItemId, path: 'ApplyId',
            request: { SeriesId: series.ItemId, Tvdb: item.Tvdb, Imdb: item.Imdb }
        };
        this.showConfirm(t('Update the ID in Emby?'), series.Name + '\n' +
            t('Match: {title} from {source}', { title: item.Title + (item.Year ? ' (' + item.Year + ')' : ''), source: item.Source }) +
            '\n' + t('Now: {ids}', { ids: idText(current.CurrentTvdb, current.CurrentImdb) }) +
            '\n' + t('After: {ids}', { ids: idText(tvdb, imdb) }),
            t('Only the TVDB and IMDb IDs of this series change. It is then scanned again. To update its title or artwork too, use Refresh metadata in Emby.'),
            t('Update ID'));
    };

    View.prototype.confirmPin = function (series, item, tvMazeId) {
        this.pendingApply = {
            seriesId: series.ItemId, path: 'TvMazeId',
            request: { SeriesId: series.ItemId, TvMazeId: tvMazeId }
        };
        this.showConfirm(t('Use this TVmaze show?'), series.Name + '\n' +
            t('Show: {title}', { title: item.Title + (item.Year ? ' (' + item.Year + ')' : '') }) + '\n' +
            t('TVmaze show ID {id}', { id: tvMazeId }),
            t('EpisodeCompass will compare this series with that TVmaze show, even when Sonarr is configured. Emby\u2019s metadata does not change. You can remove the match later.'),
            t('Use this show'));
    };

    View.prototype.showConfirm = function (title, text, note, action) {
        var view = this.view;
        view.querySelector('#ecApplyTitle').textContent = title;
        view.querySelector('#ecApplyText').textContent = text;
        view.querySelector('#ecApplyNote').textContent = note;
        view.querySelector('#ecApplyConfirm span').textContent = action;
        view.querySelector('#ecApplyDialog').showModal();
    };

    View.prototype.lookUp = function (seriesId) {
        var self = this;
        var entered = (this.manualText[seriesId] || '').trim();
        var match = /^(\d{1,9})$/.exec(entered) || /tvmaze\.com\/shows\/(\d{1,9})/i.exec(entered);
        var done = function (state) {
            self.manual[seriesId] = state;
            self.render(false);
        };
        if (!match) return done({ Message: t('Enter the number from the TVmaze page address, such as 82.') });
        var id = Number(match[1]);
        done({ loading: t('Looking up the show...') });
        call('GET', 'TvMaze/' + id).then(function (result) {
            result.tvMazeId = id;
            done(result);
        }, function () { done({ Message: t('The show could not be looked up.') }); });
    };

    View.prototype.saveTvMazeId = function (seriesId, tvMazeId) {
        var self = this;
        this.clearNotice();
        call('POST', 'TvMazeId', { SeriesId: seriesId, TvMazeId: tvMazeId }).then(function (result) {
            if (!result.Success) return self.showError(result.Message);
            self.scanRunning = true;
            self.notify(m(result.Message), 'apply', 'success');
            self.refresh();
        }, function () { self.showError(t('The TVmaze match was not changed.')); });
    };

    View.prototype.applyId = function () {
        var self = this;
        var pending = this.pendingApply;
        this.pendingApply = null;
        this.view.querySelector('#ecApplyDialog').close();
        if (!pending) return;
        this.clearNotice();
        if (pending.simple) {
            call('POST', pending.path, pending.request).then(function (result) {
                if (!result.Success) return self.showError(result.Message);
                self.notify(m(result.Message), 'apply', 'success');
                self.refresh();
            }, function () { self.showError(t('The change was not saved.')); });
            return;
        }
        var show = function (state) {
            self.suggestions[pending.seriesId] = state;
            self.render(false);
        };
        var previous = this.suggestions[pending.seriesId];
        show({ loading: t('Saving...') });
        call('POST', pending.path, pending.request).then(function (result) {
            if (!result.Success) {
                show(previous);
                return self.showError(result.Message);
            }
            self.scanRunning = true;
            delete self.manual[pending.seriesId];
            delete self.manualText[pending.seriesId];
            show({ applied: result.Message });
            self.notify(m(result.Message), 'apply', 'success');
            self.refresh();
        }, function () {
            show(previous);
            self.showError(t('The change was not saved.'));
        });
    };

    View.prototype.changeLock = function (locked) {
        var self = this;
        this.lockChanging = true;
        this.lockGeneration++;
        this.renderLock();
        return call('POST', 'SettingsLock', { Locked: locked }).then(function (result) {
            self.locked = result.Locked;
        }, function () {
            self.locked = undefined;
        }).then(function () {
            self.lockChanging = false;
            self.renderLock();
            if (!locked && self.locked === false) self.view.querySelector('#ecPanel').open = true;
        });
    };

    View.prototype.setPanel = function (level, text) {
        var panel = this.view.querySelector('#ecPanel');
        var attention = level === 'error' || level === 'warning';
        // Starts collapsed unless something needs attention; later changes never close an open panel.
        if (this.settingsLevel === undefined) panel.open = attention;
        else if (attention) panel.open = true;
        this.settingsLevel = level;
        panel.dataset.level = level;
        this.view.querySelector('#ecPanelState').textContent = text;
    };

    View.prototype.markInvalid = function (ids) {
        this.view.querySelectorAll('.ecInvalid').forEach(function (node) { node.classList.remove('ecInvalid'); });
        var view = this.view;
        ids.forEach(function (id) {
            var field = view.querySelector(id).closest('.inputContainer');
            field.classList.add('ecInvalid');
            var group = field.closest('.ecGroup');
            if (group) group.open = true;
        });
    };

    // Groups open when they hold something to review or fix; otherwise they keep the state the administrator chose.
    View.prototype.openGroups = function () {
        var self = this;
        var s = this.settings || {};
        this.view.querySelectorAll('.ecGroup').forEach(function (group) {
            if (!s.ReviewedRevision || group.querySelector('.ecNew, .ecInvalid')) group.open = true;
            else if (self.groupOpen[group.id] !== undefined) group.open = self.groupOpen[group.id];
        });
    };

    // One line under each group heading says what its settings are, so closed groups still show the essentials.
    View.prototype.renderGroupStates = function () {
        var view = this.view;
        var on = this.sourceDraft.filter(function (s) { return s.on; }).map(function (s) { return s.id; });
        var sources = on.length ? sourceText(on) : t('No source is turned on.');
        if (view.querySelector('#ecSpecials').checked) sources += ' \u00B7 ' + t('Specials included');
        view.querySelector('#ecSourcesState').textContent = sources;
        var badges = [['#ecMissingBadges', 'missing'], ['#ecUpcomingBadges', 'upcoming'], ['#ecContinuingBadge', 'continuing'],
            ['#ecEndedBadge', 'ended']].filter(function (b) { return view.querySelector(b[0]).checked; })
            .map(function (b) { return t(kindLabels[b[1]]); });
        var language = view.querySelector('#ecBadgeLanguage').value;
        view.querySelector('#ecBadgesState').textContent = (badges.length ? badges.join(', ') : t('No badges')) +
            (language ? ' \u00B7 ' + languageName(language) : '');
        var full = view.querySelector('#ecNotifyFull').checked, series = view.querySelector('#ecNotifySeries').checked;
        view.querySelector('#ecNotifyState').textContent = full && series ? t('Full and single-series scans')
            : full ? t('Full scans') : series ? t('Single-series scans only') : t('Off');
    };

    View.prototype.renderSources = function () {
        var self = this;
        var view = this.view;
        var list = view.querySelector('#ecSourceOrder');
        list.textContent = '';
        var draft = this.sourceDraft;
        var sonarrSet = !!(this.settings && this.settings.SonarrUrl);
        draft.forEach(function (item, index) {
            var row = element('li', 'ecSource' + (item.on ? '' : ' ecSourceOff'));
            var line = element('div', 'ecRow');
            var toggle = element('label', 'ecToggle');
            var box = element('input');
            box.type = 'checkbox';
            box.checked = item.on;
            box.setAttribute('aria-label', t('Use {source}', { source: t(sourceNames[item.id]) }));
            box.addEventListener('change', function () {
                item.on = box.checked;
                self.renderSources();
            });
            toggle.appendChild(box);
            toggle.appendChild(element('span', 'ecSourceName', t(sourceNames[item.id])));
            line.appendChild(toggle);
            [[-1, '\u2191', 'Move {source} up'], [1, '\u2193', 'Move {source} down']].forEach(function (move) {
                var target = index + move[0];
                var button = themedButton(move[1]);
                button.setAttribute('aria-label', t(move[2], { source: t(sourceNames[item.id]) }));
                button.disabled = target < 0 || target >= draft.length;
                button.addEventListener('click', function () {
                    draft.splice(target, 0, draft.splice(index, 1)[0]);
                    self.renderSources();
                    var again = list.querySelectorAll('li')[target];
                    var focus = again && again.querySelectorAll('button')[move[0] < 0 ? 0 : 1];
                    if (focus && !focus.disabled) focus.focus();
                });
                line.appendChild(button);
            });
            if (!item.on) line.appendChild(element('span', 'ecNote', t('Off')));
            else if (item.id === 'Sonarr' && !sonarrSet) line.appendChild(element('span', 'ecNote', t('Skipped until a Sonarr URL is set.')));
            row.appendChild(line);
            row.appendChild(element('div', 'ecNote', t(sourceHelp[item.id])));
            list.appendChild(row);
        });
        this.renderGroupStates();
    };

    View.prototype.setSeriesSource = function (seriesId, source) {
        var self = this;
        this.clearNotice();
        call('POST', 'SeriesSource', { SeriesId: seriesId, Source: source }).then(function (result) {
            if (!result.Success) {
                self.showError(result.Message);
                return self.render(true);
            }
            self.scanRunning = true;
            self.notify(m(result.Message), 'apply', 'success');
            self.refresh();
        }, function () {
            self.showError(t('The episode source was not changed.'));
            self.render(true);
        });
    };

    // Red: a required setting is missing or Sonarr does not work. Orange: unreviewed settings. Green: neither.
    View.prototype.checkSettings = function () {
        var self = this;
        var s = this.settings;
        if (!s) return;
        var check = this.checkGeneration = (this.checkGeneration || 0) + 1;
        var reviewed = s.ReviewedRevision;
        this.view.querySelectorAll('[data-since]').forEach(function (node) {
            node.classList.toggle('ecNew', reviewed > 0 && Number(node.dataset.since) > reviewed);
        });
        // A new install pre-selects a badge language; it stays highlighted until saved.
        if (!s.BadgeLanguage) this.view.querySelector('#ecBadgeLanguageBox').classList.add('ecNew');
        var order = (s.SourceOrder || []).filter(function (id) { return id !== 'Sonarr' || s.SonarrUrl; });
        var source = order.length ? t('Episode sources: {order}.', { order: sourceText(order) })
            : t('No episode source can be used. Turn on a source, or set up Sonarr.');
        var level = 'success', text = t('Saved.') + ' ' + source;
        if (!reviewed) {
            level = 'warning';
            text = t('Not reviewed yet. Check the settings and save.') + ' ' + source;
        } else if (reviewed < s.CurrentRevision) {
            level = 'warning';
            text = t('New settings are available. Review the highlighted fields and save.');
        } else if (!order.length) level = 'warning';
        this.markInvalid([]);
        this.openGroups();
        if (!s.SonarrUrl) return this.setPanel(level, text);
        if (!s.HasSonarrApiKey) {
            this.markInvalid(['#ecSonarrKey']);
            return this.setPanel('error', t('A Sonarr API key is required when a Sonarr URL is set.'));
        }
        if (this.settingsLevel !== 'error') this.setPanel(level === 'success' ? '' : level, t('Checking the Sonarr connection...'));
        var failed = function (message) {
            if (check !== self.checkGeneration) return;
            self.markInvalid(['#ecSonarrUrl', '#ecSonarrKey']);
            self.setPanel('error', t('Sonarr is not working: {reason}', { reason: m(message) }));
        };
        call('POST', 'TestSonarr', { SonarrUrl: s.SonarrUrl, SonarrApiKey: '' }).then(function (result) {
            if (!result.Success) return failed(result.Message);
            if (check === self.checkGeneration) self.setPanel(level, text);
        }, function () { failed(t('the connection could not be checked.')); });
    };

    View.prototype.badgeLanguage = function (code) {
        return ((this.settings && this.settings.BadgeLanguages) || []).filter(function (l) { return l.Code === code; })[0];
    };

    // The bundled badge language for an Emby display language, or null.
    View.prototype.badgeLanguageFor = function (locale) {
        var code = localization.normalizeLocale(locale) || '';
        while (code) {
            if (badgeAliases[code]) code = badgeAliases[code];
            if (this.badgeLanguage(code)) return code;
            code = code.lastIndexOf('-') < 0 ? '' : code.substring(0, code.lastIndexOf('-'));
        }
        return null;
    };

    View.prototype.showBadgeLanguage = function (s) {
        var view = this.view;
        var select = view.querySelector('#ecBadgeLanguage');
        select.textContent = '';
        (s.BadgeLanguages || []).forEach(function (language) {
            var option = element('option', '', languageName(language.Code));
            option.value = language.Code;
            select.appendChild(option);
        });
        // New installs suggest the administrator's language; upgrades keep English until a language is saved.
        select.value = s.BadgeLanguage || (!s.ReviewedRevision && this.badgeLanguageFor(this.adminLocale)) || 'en';
        var overrides = s.BadgeOverrides || {};
        var fields = view.querySelector('#ecOverrideFields');
        fields.textContent = '';
        var self = this;
        badgeKinds.forEach(function (kind) {
            var row = element('div', 'ecRow ecOverride');
            var label = element('label', 'ecField');
            label.appendChild(element('span', '', t(kindLabels[kind])));
            var input = element('input');
            input.type = 'text';
            input.maxLength = 40;
            input.dataset.kind = kind;
            input.value = overrides[kind] || '';
            input.addEventListener('input', function () { self.renderBadgeLanguage(); });
            label.appendChild(input);
            row.appendChild(label);
            var clear = themedButton(t('Clear'));
            clear.setAttribute('aria-label', t('Clear the {word} word', { word: t(kindLabels[kind]) }));
            clear.addEventListener('click', function () {
                input.value = '';
                self.renderBadgeLanguage();
            });
            row.appendChild(clear);
            var state = element('div', 'ecNote');
            state.dataset.state = kind;
            row.appendChild(state);
            fields.appendChild(row);
        });
        this.renderBadgeLanguage();
    };

    // The four words of the selected language and any typed overrides, drawn where the server cannot draw them.
    View.prototype.candidateWords = function () {
        var s = this.settings || {};
        var view = this.view;
        var code = view.querySelector('#ecBadgeLanguage').value;
        var language = this.badgeLanguage(code);
        var result = { code: code, language: language, words: null, problem: null, overrides: {}, cleared: [], overrideProblems: {} };
        if (language && !language.BuiltIn && !(s.BadgeLanguage === code && s.DrawnLanguage === code)) {
            result.words = {};
            badgeKinds.forEach(function (kind) {
                if (result.problem) return;
                var drawn = drawWord(language.Words[kind], language.RightToLeft);
                if (drawn.problem) result.problem = drawn.problem;
                else result.words[kind] = drawn.word;
            });
        }
        var saved = s.BadgeOverrides || {};
        view.querySelectorAll('#ecOverrideFields input').forEach(function (input) {
            var kind = input.dataset.kind;
            var value = input.value.trim();
            if (value === (saved[kind] || '')) return;
            if (!value) {
                if (saved[kind]) result.cleared.push(kind);
                return;
            }
            var drawn = drawWord(value, rightToLeftText.test(value));
            if (drawn.problem) result.overrideProblems[kind] = drawn.problem;
            else result.overrides[kind] = drawn.word;
        });
        return result;
    };

    View.prototype.renderBadgeLanguage = function () {
        var self = this;
        var view = this.view;
        var s = this.settings;
        if (!s) return;
        var candidate = this.candidateWords();
        var language = candidate.language;
        view.querySelector('#ecBadgeDraft').hidden = !language || language.Reviewed;
        var notes = [];
        if (candidate.problem)
            notes.push(t('The badge words cannot be drawn: {reason} Badges keep their current words.', { reason: candidate.problem }));
        else if (language && !language.BuiltIn && candidate.words)
            notes.push(t('When you save, this page draws these words with your browser\u2019s fonts. Until then badges stay in their current language.'));
        if (s.BadgeLanguage && s.DrawnLanguage !== s.BadgeLanguage)
            notes.push(t('Badges are in English because the words for the saved language have not been drawn. Save the settings again in a browser that shows them.'));
        var admin = this.badgeLanguageFor(this.adminLocale);
        if (s.BadgeLanguage && admin && admin !== candidate.code)
            notes.push(t('Your Emby display language is {language}; badges stay in the language chosen here.', { language: languageName(admin) }));
        (s.InvalidOverrides || []).forEach(function (kind) {
            notes.push(t('Your saved {word} word could not be used, so the bundled word is shown. Enter it again or clear it.', { word: t(kindLabels[kind]) }));
        });
        view.querySelector('#ecBadgeNote').textContent = notes.join(' ');
        view.querySelectorAll('#ecOverrideFields [data-state]').forEach(function (node) {
            var kind = node.dataset.state;
            node.textContent = candidate.overrideProblems[kind]
                ? t('Not usable: {reason} The bundled word is used.', { reason: candidate.overrideProblems[kind] })
                : (s.BadgeOverrides || {})[kind] ? '' : t('Bundled word: {word}', { word: (language || {}).Words ? language.Words[kind] : '' });
        });

        clearTimeout(this.previewTimer);
        this.previewTimer = setTimeout(function () {
            var generation = self.previewGeneration = (self.previewGeneration || 0) + 1;
            call('POST', 'BadgePreview', {
                BadgeLanguage: candidate.problem ? s.BadgeLanguage : candidate.code,
                BadgeWords: candidate.problem ? null : candidate.words,
                Overrides: candidate.overrides,
                Cleared: candidate.cleared
            }).then(function (preview) {
                if (generation !== self.previewGeneration) return;
                var image = view.querySelector('#ecBadgePreview');
                image.src = preview.Image;
                image.hidden = false;
                view.querySelector('#ecPreviewNote').textContent = preview.Language !== candidate.code
                    ? t('The preview is in English because the words for the chosen language are not drawn yet.') : '';
            }, function () {
                view.querySelector('#ecPreviewNote').textContent = t('The preview could not be drawn.');
            });
        }, 250);
    };

    View.prototype.showSettings = function (s, keepPanel) {
        var view = this.view;
        view.querySelector('#ecSonarrUrl').value = s.SonarrUrl || '';
        view.querySelector('#ecSonarrKey').value = '';
        // The key never leaves the server, so a masked placeholder stands in for a saved one.
        view.querySelector('#ecSonarrKey').placeholder = s.HasSonarrApiKey ? '\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022 ' + t('(saved)') : '';
        view.querySelector('#ecKeyNote').textContent = s.HasSonarrApiKey
            ? t('An API key is saved and hidden. Leave blank to keep it, or type a new one to replace it (required if you change the URL).')
            : t('No API key saved. Find it in Sonarr under Settings > General.');
        view.querySelector('#ecClearKey').checked = false;
        view.querySelector('#ecSpecials').checked = !!s.IncludeSpecials;
        view.querySelector('#ecMissingBadges').checked = !!s.ShowMissingBadges;
        view.querySelector('#ecUpcomingBadges').checked = !!s.ShowUpcomingBadges;
        view.querySelector('#ecCurrentSeason').checked = !!s.SeriesBadgeCurrentSeasonOnly;
        view.querySelector('#ecContinuingBadge').checked = !!s.ShowContinuingBadge;
        view.querySelector('#ecEndedBadge').checked = !!s.ShowEndedBadge;
        view.querySelector('#ecNotifyFull').checked = !!s.NotifyFullScans;
        view.querySelector('#ecNotifySeries').checked = !!s.NotifySeriesScans;
        view.querySelector('#ecVersion').textContent = s.Version ? t('Plugin Version: {version}', { version: s.Version }) : '';
        this.settings = s;
        this.sourceDraft = draftSources(s.SourceOrder || []);
        view.querySelector('#ecSourceDefault').textContent = t('Default order: {order}. Emby metadata is off by default while its missing-episode placeholders are being checked on more Emby versions; turn it on and move it up to use it.',
            { order: sourceText(s.DefaultSourceOrder || []) });
        this.renderSources();
        this.showBadgeLanguage(s);
        this.renderGroupStates();
        // After saving, the panel stays as it was so the result message remains visible.
        if (!keepPanel) this.settingsLevel = undefined;
        this.checkSettings();
        this.locked = s.Locked;
        this.renderLock();
    };

    View.prototype.save = function () {
        var self = this;
        var view = this.view;
        if (this.locked !== false || this.lockChanging) {
            this.notify(this.scanRunning ? t('Settings cannot be changed while a scan is running.')
                : t('Settings are locked. Turn off the lock switch to make changes.'), 'lock');
            return;
        }
        this.clearNotice();
        var sourceOrder = this.sourceDraft.filter(function (s) { return s.on; }).map(function (s) { return s.id; });
        if (!sourceOrder.length) {
            view.querySelector('#ecSourcesGroup').open = true;
            this.notify(t('Turn on at least one episode source.'), 'saved');
            return;
        }
        var candidate = this.candidateWords();
        var problems = [];
        if (candidate.problem)
            problems.push(t('The badge words cannot be drawn: {reason} Badges keep their current words.', { reason: candidate.problem }));
        Object.keys(candidate.overrideProblems).forEach(function (kind) {
            problems.push(t('{word}: {reason}', { word: t(kindLabels[kind]), reason: candidate.overrideProblems[kind] }));
        });
        loading.show();
        // Overrides first: saving the settings locks them again.
        var overrides = Object.keys(candidate.overrides).map(function (kind) { return { Kind: kind, Word: candidate.overrides[kind] }; })
            .concat(candidate.cleared.map(function (kind) { return { Kind: kind, Word: null }; }));
        var saveOverrides = overrides.reduce(function (previous, request) {
            return previous.then(function () {
                return call('POST', 'BadgeWord', request).then(function (result) {
                    if (!result.Success) problems.push(t('{word}: {reason}', { word: t(kindLabels[request.Kind]), reason: m(result.Message) }));
                });
            });
        }, Promise.resolve());
        saveOverrides.then(function () {
            return call('POST', 'Settings', {
                SonarrUrl: view.querySelector('#ecSonarrUrl').value,
                SonarrApiKey: view.querySelector('#ecSonarrKey').value,
                ClearSonarrApiKey: view.querySelector('#ecClearKey').checked,
                IncludeSpecials: view.querySelector('#ecSpecials').checked,
                ShowMissingBadges: view.querySelector('#ecMissingBadges').checked,
                ShowUpcomingBadges: view.querySelector('#ecUpcomingBadges').checked,
                SeriesBadgeCurrentSeasonOnly: view.querySelector('#ecCurrentSeason').checked,
                ShowContinuingBadge: view.querySelector('#ecContinuingBadge').checked,
                ShowEndedBadge: view.querySelector('#ecEndedBadge').checked,
                SourceOrder: sourceOrder,
                NotifyFullScans: view.querySelector('#ecNotifyFull').checked,
                NotifySeriesScans: view.querySelector('#ecNotifySeries').checked,
                BadgeLanguage: candidate.problem ? null : candidate.code,
                BadgeWords: candidate.problem ? null : candidate.words
            });
        }).then(function (s) {
            loading.hide();
            self.showSettings(s, true);
            if (s.BadgeNote) problems.push(m(s.BadgeNote));
            if (problems.length) self.notify(t('Saved, except:') + ' ' + problems.join(' '), 'saved');
            else if (s.ScanNeeded) self.notify(t('Saved. Run a scan to apply the changes.'), 'scanNeeded');
            else self.notify(t('Saved.'), 'saved', 'success');
            if (s.ScanNeeded) view.querySelector('#ecScanPanel').open = true;
            self.refresh();
        }, function () {
            loading.hide();
            self.showError(t('Settings were not saved. Unlock settings and check that the Sonarr URL is a valid http or https address.'));
            self.checkGeneration = (self.checkGeneration || 0) + 1;
            self.setPanel('error', t('Settings were not saved.'));
        });
    };

    View.prototype.test = function () {
        var self = this;
        var view = this.view;
        this.notify(t('Testing...'), 'test');
        var entered = {
            SonarrUrl: view.querySelector('#ecSonarrUrl').value.trim(),
            SonarrApiKey: view.querySelector('#ecSonarrKey').value
        };
        call('POST', 'TestSonarr', entered).then(function (result) {
            self.notify(m(result.Message), 'test', result.Success ? 'success' : 'warning');
            // The border reflects the saved settings; unsaved entries only highlight their fields.
            if (self.settings && entered.SonarrUrl === self.settings.SonarrUrl && !entered.SonarrApiKey) self.checkSettings();
            else self.markInvalid(result.Success ? [] : ['#ecSonarrUrl', '#ecSonarrKey']);
        }, function () {
            self.showError(t('The connection test failed.'));
        });
    };

    View.prototype.start = function (path) {
        var self = this;
        this.clearNotice();
        call('POST', path).then(function (result) {
            if (!result.Success) self.showError(result.Message);
            self.refresh();
        }, function () { self.showError(t('The scan could not be started.')); });
    };

    View.prototype.refresh = function () {
        var self = this;
        clearTimeout(this.timer);
        if (!this.active) return;
        var generation = this.lockGeneration;
        call('GET', 'Status').then(function (data) {
            self.data = data;
            self.clearNotice('status');
            if (!data.ScanNeeded) self.clearNotice('scanNeeded');
            // A finished scan is a good time to notice that Sonarr stopped working.
            if (self.scanRunning && data.Scan.State !== 'Running') {
                self.checkSettings();
                Object.keys(self.suggestions).forEach(function (id) {
                    if (self.suggestions[id].applied) delete self.suggestions[id];
                });
            }
            self.scanRunning = data.Scan.State === 'Running';
            if (generation === self.lockGeneration && !self.lockChanging) self.locked = data.SettingsLocked;
            self.renderLock();
            self.renderScan(data.Scan);
            self.renderScanPanel(data);
            self.render(false);
            if (self.active) self.timer = setTimeout(function () { self.refresh(); }, data.Scan.State === 'Running' ? 2000 : 30000);
        }, function () {
            self.notify(t('Status could not be loaded. Administrator access is required.'), 'status');
        });
    };

    View.prototype.renderScan = function (scan) {
        var view = this.view;
        var running = scan.State === 'Running';
        var text;
        if (running)
            text = t('{scope}: {done} of {total}', { scope: m(scan.Scope), done: scan.Done, total: scan.Total }) +
                (scan.Current ? ' \u2014 ' + scan.Current : '');
        else if (scan.State === 'Idle')
            text = t('No scan has run since the server started.');
        else
            text = t(scanStates[scan.State] || scan.State) + ' \u00B7 ' + m(scan.Scope) + ' \u00B7 ' + t('{done} of {total}', { done: scan.Done, total: scan.Total }) +
                ' \u00B7 ' + when(scan.Finished) + (scan.Message ? ' \u00B7 ' + m(scan.Message) : '');
        view.querySelector('#ecScanState').textContent = text;

        var progress = view.querySelector('#ecProgress');
        progress.classList.toggle('hide', !running);
        progress.value = scan.Total ? 100 * scan.Done / scan.Total : 0;
        view.querySelector('#ecCancel').classList.toggle('hide', !running);
        view.querySelector('#ecScanAll').disabled = running;
        var failures = view.querySelector('#ecFailures');
        failures.textContent = '';
        (scan.Failures || []).slice(0, 10).forEach(function (line) { failures.appendChild(element('div', '', m(line))); });
        if (scan.FailureCount > 10) failures.appendChild(element('div', '', t('and {count} more.', { count: scan.FailureCount - 10 })));
    };

    // Green: a full scan finished in the last day. Orange: none did. Red: nothing is scheduled.
    View.prototype.renderScanPanel = function (data) {
        var scan = data.Scan;
        var last = data.LastFullScan ? new Date(data.LastFullScan) : null;
        var recent = last && Date.now() - last.getTime() < 24 * 60 * 60 * 1000;
        var lastText = last ? t('Last full scan {when}.', { when: when(data.LastFullScan) }) : t('No full scan has completed yet.');
        var level, text;
        if (scan.State === 'Running') {
            level = 'running';
            text = t('Scanning: {done} of {total}.', { done: scan.Done, total: scan.Total }) + ' ' + lastText;
        } else if (data.ScheduleProblem) {
            level = 'error';
            text = t('No scheduled scan.') + ' ' + m(data.ScheduleProblem) + ' ' + lastText;
        } else if (scan.State === 'Failed') {
            level = 'warning';
            text = t('The last scan failed: {reason}', { reason: m(scan.Message) }) + ' ' + lastText;
        } else if (data.ScanNeeded && last) {
            level = 'warning';
            text = t('Settings changed. Run a scan to apply them.') + ' ' + lastText;
        } else if (recent) {
            level = 'success';
            text = lastText;
        } else {
            level = 'warning';
            text = last ? t('No full scan in the last 24 hours.') + ' ' + lastText : lastText;
        }
        var panel = this.view.querySelector('#ecScanPanel');
        this.view.querySelector('#ecScanSummary').textContent = text;
        this.view.querySelector('#ecScanBadge').hidden = scan.State !== 'Running';
        if (level === this.scanLevel) return;
        // Only a healthy panel starts collapsed; later changes never close a panel the user is reading.
        if (this.scanLevel === undefined) panel.open = level !== 'success';
        else if (level !== 'success') panel.open = true;
        this.scanLevel = level;
        panel.dataset.level = level;
    };

    View.prototype.render = function (force) {
        if (!this.data) return;
        var self = this;
        var view = this.view;
        var filter = view.querySelector('#ecFilter').value;
        var search = view.querySelector('#ecSearch').value.trim().toLowerCase();
        var all = this.data.Series || [];
        var active = all.filter(function (s) { return !isIgnored(self, s); });
        var shown = all.filter(function (s) {
            if (search && (s.Name || '').toLowerCase().indexOf(search) < 0) return false;
            if (filter === 'all') return true;
            if (filter === 'ignored') return isIgnored(self, s);
            if (isIgnored(self, s)) return false;
            if (filter === 'missing') return s.Missing > 0;
            if (filter === 'upcoming') return s.Upcoming > 0;
            if (filter === 'unknown') return isUncertain(s);
            if (filter === 'attention') return needsAttention(s);
            if (filter === 'complete') return s.State === 'Complete' && !isStale(s);
            if (filter === 'artwork') return hasUnbadgeableArtwork(s);
            return true;
        });
        shown.sort(function (a, b) {
            return (b.Missing > 0) - (a.Missing > 0) || (a.Name || '').localeCompare(b.Name || '');
        });

        view.querySelector('#ecAttentionOption').textContent = t('Needs attention ({count})', { count: active.filter(needsAttention).length });
        view.querySelector('#ecIgnoredOption').textContent = t('Ignored ({count})', { count: all.length - active.length });
        view.querySelector('#ecArtworkOption').textContent = t('Artwork without badges ({count})', { count: active.filter(hasUnbadgeableArtwork).length });
        var key = JSON.stringify([shown, this.data.HiddenBadges, this.data.TvMazeIds, this.data.Ignored, this.data.EpisodeLists,
            this.data.SeriesSources, this.suggestions, this.manual, this.locked, this.scanRunning]);
        if (!force && key === this.lastRender) return;
        this.lastRender = key;

        var missing = active.filter(function (s) { return s.Missing > 0; }).length;
        var uncertain = active.filter(isUncertain).length;
        var visible = Math.min(shown.length, this.limit);
        view.querySelector('#ecSummary').textContent = t('{visible} of {total} series shown; {missing} with missing episodes, {uncertain} unknown or stale.',
            { visible: visible, total: all.length, missing: missing, uncertain: uncertain });
        view.querySelector('#ecMore').classList.toggle('hide', shown.length <= this.limit);

        var container = view.querySelector('#ecSeries');
        var open = {};
        container.querySelectorAll('details[open]').forEach(function (d) { open[d.dataset.id] = true; });
        // Redrawing must not take the cursor out of an ID being typed.
        var typing = container.contains(document.activeElement) ? document.activeElement.dataset.manual : null;
        container.textContent = '';
        shown.slice(0, this.limit).forEach(function (s) { container.appendChild(seriesCard(self, s, !!open[s.ItemId])); });
        var field = typing && container.querySelector('input[data-manual="' + typing + '"]');
        if (field) field.focus();
        if (!shown.length)
            container.appendChild(element('div', 'ecNote', search ? t('No matching series in this view.') : t(emptyMessages[all.length ? filter : 'all'])));
    };

    return View;
});
