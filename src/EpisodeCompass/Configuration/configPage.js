define(['baseView', 'loading', 'emby-input', 'emby-button', 'emby-checkbox', 'emby-scroller', 'emby-linkbutton'], function (BaseView, loading) {
    'use strict';

    var stateLabels = {
        Unknown: 'Unknown',
        Missing: 'Missing episodes',
        UpToDate: 'Up to date',
        Complete: 'Complete',
        NotAired: 'Not yet aired'
    };
    var airingLabels = { Continuing: 'Ongoing', Ended: 'Ended', Upcoming: 'Upcoming series', Unknown: 'Airing status unknown' };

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
        if (!value) return 'never';
        var date = new Date(value);
        return isNaN(date.getTime()) ? 'unknown' : date.toLocaleString();
    }

    var pageSize = 50;
    var emptyMessages = {
        missing: 'No scanned series are missing aired episodes. Use Show to see other series.',
        upcoming: 'No series have upcoming episodes.',
        unknown: 'No series are unknown or stale.',
        attention: 'No series need attention.',
        complete: 'No series are complete.',
        all: 'No series have been scanned yet.'
    };

    function isUncertain(series) {
        return series.State === 'Unknown' || series.Unverified > 0 || isStale(series);
    }

    // Scanned, but the series could not be matched or checked; usually something the administrator can fix.
    function needsAttention(series) {
        return !!series.LastAttempt && (series.State === 'Unknown' || series.Unverified > 0);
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
        if (item.Missing > 0) container.appendChild(element('span', 'ecPill ecMissing', '\u26A0 ' + item.Missing + ' missing aired'));
        else container.appendChild(element('span', 'ecPill' + tone, stateLabels[state] || state));
        if (item.Upcoming > 0) container.appendChild(element('span', 'ecPill ecUpcoming', item.Upcoming + ' upcoming'));
        if (item.Unverified > 0) container.appendChild(element('span', 'ecPill ecWarn', item.Unverified + ' unverified'));
        if (item.UnknownDate > 0) container.appendChild(element('span', 'ecPill', item.UnknownDate + ' without air date'));
    }

    function badgeToggle(view, series, season, label) {
        var key = season === null ? series.ItemId : series.ItemId + ':' + season;
        var wrapper = element('label', 'ecToggle');
        var box = element('input');
        box.type = 'checkbox';
        box.checked = (view.data.HiddenBadges || []).indexOf(key) < 0;
        box.disabled = view.locked !== false;
        wrapper.title = box.disabled ? 'Unlock Settings to change.'
            : 'Missing and upcoming badges on this ' + (season === null ? 'series poster' : 'season poster');
        box.setAttribute('aria-label', label + ' for ' + series.Name + (season === null ? '' : ', season ' + season));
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
        return ids.join(', ') || 'none';
    }

    function poster(item) {
        if (!item.ImageUrl) return element('div', 'ecPoster ecNoPoster', 'No image');
        var image = element('img', 'ecPoster');
        image.loading = 'lazy';
        image.referrerPolicy = 'no-referrer';
        image.alt = 'Poster for ' + item.Title;
        image.src = item.ImageUrl;
        return image;
    }

    function newWindowLink(text, href, name) {
        var link = element('a', 'button-link', text);
        link.href = href;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        link.setAttribute('aria-label', text + ': ' + name + ' (opens in a new window)');
        return link;
    }

    function addSourceLinks(links, view, item, name) {
        var sonarr = ((view.settings && view.settings.SonarrUrl) || '').replace(/\/+$/, '');
        if (item.SonarrSlug && /^https?:\/\//i.test(sonarr))
            links.appendChild(newWindowLink('View in Sonarr', sonarr + '/series/' + encodeURIComponent(item.SonarrSlug), name));
        if (item.SourceUrl && /^https:\/\/www\.tvmaze\.com\//.test(item.SourceUrl))
            links.appendChild(newWindowLink('View in TVmaze', item.SourceUrl, name));
    }

    // tvMazeId is set for a show looked up by hand; choosing it pins that show instead of writing IDs to Emby.
    function matchRow(view, series, current, item, tvMazeId) {
        var row = element('div', 'ecMatch');
        row.appendChild(poster(item));
        var text = element('div', 'ecMatchText');
        text.appendChild(element('div', 'ecName', item.Title + (item.Year ? ' (' + item.Year + ')' : '')));
        text.appendChild(element('div', '', tvMazeId ? 'TVmaze show ID ' + tvMazeId
            : 'From ' + item.Source + ': ' + idText(item.Tvdb, item.Imdb)));
        if (!tvMazeId && (current.CurrentTvdb || current.CurrentImdb))
            text.appendChild(element('div', '', 'Emby now has: ' + idText(current.CurrentTvdb, current.CurrentImdb)));
        var links = element('div', 'ecLinks');
        addSourceLinks(links, view, item, item.Title);
        text.appendChild(links);
        var use = themedButton(tvMazeId ? 'Match to TVmaze show ' + tvMazeId
            : 'Save ' + item.Source + '\u2019s ' + idText(item.Tvdb, item.Imdb) + ' to Emby');
        use.setAttribute('aria-label', use.textContent + ': ' + item.Title + ', for ' + series.Name);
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
        label.appendChild(element('span', '', 'Or enter a TVmaze show ID or page address'));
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
        var button = themedButton('Look up');
        button.setAttribute('aria-label', 'Look up the TVmaze show for ' + series.Name);
        button.addEventListener('click', function () { view.lookUp(series.ItemId); });
        block.appendChild(button);
        var state = view.manual[series.ItemId];
        if (state) {
            if (state.loading) block.appendChild(element('div', 'ecNote', state.loading));
            else if (!state.Success) block.appendChild(element('div', 'ecNote', state.Message));
            else block.appendChild(matchRow(view, series, {}, state.Items[0], state.tvMazeId));
        }
        return block;
    }

    function suggestionBlock(view, series) {
        var block = element('div', 'ecSuggest');
        var state = view.suggestions[series.ItemId];
        if (!state) {
            var button = themedButton('Suggest an ID');
            button.addEventListener('click', function () { view.suggest(series.ItemId); });
            block.appendChild(button);
        } else if (state.loading) {
            block.textContent = state.loading;
        } else if (state.applied) {
            block.textContent = state.applied;
        } else {
            if (!state.Success) block.appendChild(element('div', '', state.Message));
            else if (!state.Items.length) block.appendChild(element('div', '', 'No match found that would change the ID.'));
            else {
                block.appendChild(element('div', '', 'Possible matches. Check the picture and title before saving an ID.'));
                state.Items.forEach(function (item) { block.appendChild(matchRow(view, series, state, item)); });
            }
            block.appendChild(manualEntry(view, series));
        }
        return block;
    }

    function seasonRow(view, series, season) {
        var row = element('div', 'ecSeason');
        row.appendChild(element('span', '', season.Number === 0 ? 'Specials' : 'Season ' + season.Number));
        pills(row, season, season.State, series.Airing);
        row.appendChild(element('span', 'ecNote', season.Available + ' available'));
        if (season.MissingEpisodes && season.MissingEpisodes.length)
            row.appendChild(element('span', 'ecNote', 'Missing: ' + season.MissingEpisodes.map(function (n) { return 'E' + n; }).join(', ')));
        if (season.Note) row.appendChild(element('span', 'ecNote', season.Note));
        row.appendChild(badgeToggle(view, series, season.Number, 'Poster badge'));
        return row;
    }

    function cardTone(series) {
        if (series.State === 'Unknown') return ' ecToneUnknown';
        if (series.Airing === 'Ended' && series.Missing > 0) return ' ecToneMissing';
        if (needsAttention(series)) return ' ecToneAttention';
        if (isContinuing(series, series.Airing)) return ' ecToneContinuing';
        return series.State === 'Complete' ? ' ecToneComplete' : '';
    }

    function seriesCard(view, series, open) {
        var card = element('div', 'ecCard' + cardTone(series));
        var row = element('div', 'ecRow');
        row.appendChild(element('span', 'ecName', series.Name));
        pills(row, series, series.State, series.Airing);
        if (isStale(series)) row.appendChild(element('span', 'ecPill ecWarn', 'Stale'));
        if (series.LastAttempt) row.appendChild(badgeToggle(view, series, null, 'Series poster badge'));
        var button = themedButton('Scan');
        button.setAttribute('aria-label', 'Scan ' + series.Name);
        button.addEventListener('click', function () { view.start('Scan/' + encodeURIComponent(series.ItemId)); });
        row.appendChild(button);
        card.appendChild(row);

        var details = [];
        if (series.Source) details.push(airingLabels[series.Airing] || series.Airing, 'Source: ' + series.Source);
        if (series.LastSuccess) details.push('Checked ' + when(series.LastSuccess));
        card.appendChild(element('div', 'ecNote', details.join(' \u00B7 ')));
        var links = element('div', 'ecLinks');
        links.appendChild(newWindowLink('View in Emby', location.href.split('#')[0] + '#!/item?id=' +
            encodeURIComponent(series.ItemId) + '&serverId=' + encodeURIComponent(ApiClient.serverId()), series.Name));
        addSourceLinks(links, view, series, series.Name);
        card.appendChild(links);
        var pinned = (view.data.TvMazeIds || {})[series.ItemId];
        if (pinned) {
            var pinRow = element('div', 'ecRow');
            pinRow.appendChild(element('span', 'ecNote', 'Matched by hand to TVmaze show ' + pinned + '.'));
            var remove = themedButton('Remove TVmaze match');
            remove.setAttribute('aria-label', 'Remove TVmaze match for ' + series.Name);
            remove.addEventListener('click', function () { view.saveTvMazeId(series.ItemId, null); });
            pinRow.appendChild(remove);
            card.appendChild(pinRow);
        }
        if (series.Message) card.appendChild(element('div', 'ecNote', series.Message));
        if (series.Error)
            card.appendChild(element('div', 'ecNote', 'Last refresh failed ' + when(series.LastAttempt) + ': ' + series.Error));
        if (needsAttention(series)) {
            if (!series.Message && !series.Error)
                card.appendChild(element('div', 'ecNote', 'No reason recorded; scan this series to get one.'));
            if (!series.Source || series.State === 'Unknown') card.appendChild(suggestionBlock(view, series));
        }

        if (series.Seasons && series.Seasons.length) {
            var seasons = element('details', 'ecSeasons');
            seasons.open = open;
            seasons.dataset.id = series.ItemId;
            seasons.appendChild(element('summary', '', 'Seasons'));
            series.Seasons.forEach(function (season) { seasons.appendChild(seasonRow(view, series, season)); });
            card.appendChild(seasons);
        }
        return card;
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

        view.querySelector('#ecLock').addEventListener('change', function () { self.changeLock(this.checked); });

        function restart() {
            self.limit = pageSize;
            self.render(true);
        }

        view.querySelector('#ecScanAll').addEventListener('click', function () { self.start('Scan'); });
        view.querySelector('#ecCancel').addEventListener('click', function () {
            call('POST', 'Cancel').then(function () { self.refresh(); }, function () { self.showError('Cancel failed.'); });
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

        view.querySelector('#ecReportBug').addEventListener('click', function () { self.openReport(false); });
        view.querySelector('#ecReportIdea').addEventListener('click', function () { self.openReport(true); });
        view.querySelector('#ecReportText').addEventListener('input', function () { self.updateReport(400); });
        view.querySelector('#ecReportReviewed').addEventListener('change', function () { self.renderReportLink(); });
        view.querySelector('#ecReportClose').addEventListener('click', function () { view.querySelector('#ecReportDialog').close(); });
        view.querySelector('#ecApplyCancel').addEventListener('click', function () { view.querySelector('#ecApplyDialog').close(); });
        view.querySelector('#ecApplyConfirm').addEventListener('click', function () { self.applyId(); });
    }

    Object.assign(View.prototype, BaseView.prototype);

    View.prototype.openReport = function (enhancement) {
        var view = this.view;
        this.enhancement = enhancement;
        view.querySelector('#ecReportTitle').textContent = enhancement ? 'Request an enhancement' : 'Report a problem';
        view.querySelector('#ecReportHelp').textContent = 'Nothing is sent until you submit the issue on GitHub. ' +
            (enhancement ? 'Version numbers are included.'
                : 'Version numbers, scan counts and the plugin\u2019s recent log lines are included. ' +
                  'Series names, addresses, paths and keys are removed from them.') +
            ' Do not type private information.';
        view.querySelector('#ecReportLabel').textContent = enhancement ? 'What would you like?' : 'What happened?';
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
                view.querySelector('#ecReportState').textContent = 'The issue text could not be prepared.';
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
        view.querySelector('#ecReportState').textContent = !described ? 'Describe it first.'
            : !this.draft ? 'Preparing...' : ready ? '' : 'Check the box after reviewing to open the issue.';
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
            : this.scanRunning ? 'Settings cannot be changed while a scan is running.' : '';
        var level = this.notice ? this.notice.level : 'warning';
        node.hidden = !text;
        node.dataset.level = level;
        // Unchanged text is left alone so screen readers do not announce it again on every refresh.
        if (node.textContent !== text) node.textContent = text;
    };

    View.prototype.showError = function (message) {
        this.notify(message, 'error');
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
            self.setPanel('error', 'Settings could not be loaded. Unlock and save them again.');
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
            pinned.dataset.pinned = String(height > 0 && height <= (document.documentElement.clientHeight - top) * .5);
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
        state.textContent = !known || this.lockChanging ? 'Checking' : this.locked ? 'Locked' : 'Unlocked';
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
        }, function () { failed('The badge setting was not saved.'); });
    };

    View.prototype.suggest = function (seriesId) {
        var self = this;
        var done = function (result) {
            self.suggestions[seriesId] = result;
            self.render(false);
        };
        done({ loading: 'Looking for suggestions...' });
        call('GET', 'Suggestions/' + encodeURIComponent(seriesId)).then(done, function () {
            done({ Success: false, Message: 'Suggestions could not be loaded.' });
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
        this.showConfirm('Update the ID in Emby?', series.Name + '\nMatch: ' + item.Title +
            (item.Year ? ' (' + item.Year + ')' : '') + ' from ' + item.Source +
            '\nNow: ' + idText(current.CurrentTvdb, current.CurrentImdb) + '\nAfter: ' + idText(tvdb, imdb),
            'Only the TVDB and IMDb IDs of this series change. It is then scanned again. To update its title or artwork too, use Refresh metadata in Emby.',
            'Update ID');
    };

    View.prototype.confirmPin = function (series, item, tvMazeId) {
        this.pendingApply = {
            seriesId: series.ItemId, path: 'TvMazeId',
            request: { SeriesId: series.ItemId, TvMazeId: tvMazeId }
        };
        this.showConfirm('Use this TVmaze show?', series.Name + '\nShow: ' + item.Title +
            (item.Year ? ' (' + item.Year + ')' : '') + '\nTVmaze show ID ' + tvMazeId,
            'EpisodeCompass will compare this series with that TVmaze show, even when Sonarr is configured. Emby\u2019s metadata does not change. You can remove the match later.',
            'Use this show');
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
        if (!match) return done({ Message: 'Enter the number from the TVmaze page address, such as 82.' });
        var id = Number(match[1]);
        done({ loading: 'Looking up the show...' });
        call('GET', 'TvMaze/' + id).then(function (result) {
            result.tvMazeId = id;
            done(result);
        }, function () { done({ Message: 'The show could not be looked up.' }); });
    };

    View.prototype.saveTvMazeId = function (seriesId, tvMazeId) {
        var self = this;
        this.clearNotice();
        call('POST', 'TvMazeId', { SeriesId: seriesId, TvMazeId: tvMazeId }).then(function (result) {
            if (!result.Success) return self.showError(result.Message);
            self.scanRunning = true;
            self.notify(result.Message, 'apply', 'success');
            self.refresh();
        }, function () { self.showError('The TVmaze match was not changed.'); });
    };

    View.prototype.applyId = function () {
        var self = this;
        var pending = this.pendingApply;
        this.pendingApply = null;
        this.view.querySelector('#ecApplyDialog').close();
        if (!pending) return;
        var show = function (state) {
            self.suggestions[pending.seriesId] = state;
            self.render(false);
        };
        var previous = this.suggestions[pending.seriesId];
        this.clearNotice();
        show({ loading: 'Saving...' });
        call('POST', pending.path, pending.request).then(function (result) {
            if (!result.Success) {
                show(previous);
                return self.showError(result.Message);
            }
            self.scanRunning = true;
            delete self.manual[pending.seriesId];
            delete self.manualText[pending.seriesId];
            show({ applied: result.Message });
            self.notify(result.Message, 'apply', 'success');
            self.refresh();
        }, function () {
            show(previous);
            self.showError('The change was not saved.');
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
        ids.forEach(function (id) { view.querySelector(id).closest('.inputContainer').classList.add('ecInvalid'); });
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
        var source = s.SonarrUrl ? 'Using Sonarr, with TVmaze for series it does not have.' : 'Using TVmaze. Sonarr is optional.';
        var level = 'success', text = 'Saved. ' + source;
        if (!reviewed) {
            level = 'warning';
            text = 'Not reviewed yet. Check the settings and save. ' + source;
        } else if (reviewed < s.CurrentRevision) {
            level = 'warning';
            text = 'New settings are available. Review the highlighted fields and save.';
        }
        this.markInvalid([]);
        if (!s.SonarrUrl) return this.setPanel(level, text);
        if (!s.HasSonarrApiKey) {
            this.markInvalid(['#ecSonarrKey']);
            return this.setPanel('error', 'A Sonarr API key is required when a Sonarr URL is set.');
        }
        if (this.settingsLevel !== 'error') this.setPanel(level === 'success' ? '' : level, 'Checking the Sonarr connection...');
        var failed = function (message) {
            if (check !== self.checkGeneration) return;
            self.markInvalid(['#ecSonarrUrl', '#ecSonarrKey']);
            self.setPanel('error', 'Sonarr is not working: ' + message);
        };
        call('POST', 'TestSonarr', { SonarrUrl: s.SonarrUrl, SonarrApiKey: '' }).then(function (result) {
            if (!result.Success) return failed(result.Message);
            if (check === self.checkGeneration) self.setPanel(level, text);
        }, function () { failed('the connection could not be checked.'); });
    };

    View.prototype.showSettings = function (s, keepPanel) {
        var view = this.view;
        view.querySelector('#ecSonarrUrl').value = s.SonarrUrl || '';
        view.querySelector('#ecSonarrKey').value = '';
        // The key never leaves the server, so a masked placeholder stands in for a saved one.
        view.querySelector('#ecSonarrKey').placeholder = s.HasSonarrApiKey ? '•••••••••••••••• (saved)' : '';
        view.querySelector('#ecKeyNote').textContent = s.HasSonarrApiKey
            ? 'An API key is saved and hidden. Leave blank to keep it, or type a new one to replace it (required if you change the URL).'
            : 'No API key saved. Find it in Sonarr under Settings > General.';
        view.querySelector('#ecClearKey').checked = false;
        view.querySelector('#ecSpecials').checked = !!s.IncludeSpecials;
        view.querySelector('#ecMissingBadges').checked = !!s.ShowMissingBadges;
        view.querySelector('#ecUpcomingBadges').checked = !!s.ShowUpcomingBadges;
        view.querySelector('#ecCurrentSeason').checked = !!s.SeriesBadgeCurrentSeasonOnly;
        view.querySelector('#ecContinuingBadge').checked = !!s.ShowContinuingBadge;
        view.querySelector('#ecEndedBadge').checked = !!s.ShowEndedBadge;
        view.querySelector('#ecVersion').textContent = s.Version ? 'Plugin Version: ' + s.Version : '';
        this.settings = s;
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
            this.notify(this.scanRunning ? 'Settings cannot be changed while a scan is running.'
                : 'Settings are locked. Turn off the lock switch to make changes.', 'lock');
            return;
        }
        this.clearNotice();
        loading.show();
        call('POST', 'Settings', {
            SonarrUrl: view.querySelector('#ecSonarrUrl').value,
            SonarrApiKey: view.querySelector('#ecSonarrKey').value,
            ClearSonarrApiKey: view.querySelector('#ecClearKey').checked,
            IncludeSpecials: view.querySelector('#ecSpecials').checked,
            ShowMissingBadges: view.querySelector('#ecMissingBadges').checked,
            ShowUpcomingBadges: view.querySelector('#ecUpcomingBadges').checked,
            SeriesBadgeCurrentSeasonOnly: view.querySelector('#ecCurrentSeason').checked,
            ShowContinuingBadge: view.querySelector('#ecContinuingBadge').checked,
            ShowEndedBadge: view.querySelector('#ecEndedBadge').checked
        }).then(function (s) {
            loading.hide();
            self.showSettings(s, true);
            if (s.ScanNeeded) self.notify('Saved. Run a scan to apply the changes.', 'scanNeeded');
            else self.notify('Saved.', 'saved', 'success');
            if (s.ScanNeeded) view.querySelector('#ecScanPanel').open = true;
            self.refresh();
        }, function () {
            loading.hide();
            self.showError('Settings were not saved. Unlock settings and check that the Sonarr URL is a valid http or https address.');
            self.checkGeneration = (self.checkGeneration || 0) + 1;
            self.setPanel('error', 'Settings were not saved.');
        });
    };

    View.prototype.test = function () {
        var self = this;
        var view = this.view;
        this.notify('Testing...', 'test');
        var entered = {
            SonarrUrl: view.querySelector('#ecSonarrUrl').value.trim(),
            SonarrApiKey: view.querySelector('#ecSonarrKey').value
        };
        call('POST', 'TestSonarr', entered).then(function (result) {
            self.notify(result.Message, 'test', result.Success ? 'success' : 'warning');
            // The border reflects the saved settings; unsaved entries only highlight their fields.
            if (self.settings && entered.SonarrUrl === self.settings.SonarrUrl && !entered.SonarrApiKey) self.checkSettings();
            else self.markInvalid(result.Success ? [] : ['#ecSonarrUrl', '#ecSonarrKey']);
        }, function () {
            self.showError('The connection test failed.');
        });
    };

    View.prototype.start = function (path) {
        var self = this;
        this.clearNotice();
        call('POST', path).then(function (result) {
            if (!result.Success) self.showError(result.Message);
            self.refresh();
        }, function () { self.showError('The scan could not be started.'); });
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
            self.notify('Status could not be loaded. Administrator access is required.', 'status');
        });
    };

    View.prototype.renderScan = function (scan) {
        var view = this.view;
        var running = scan.State === 'Running';
        var text;
        if (running)
            text = scan.Scope + ': ' + scan.Done + ' of ' + scan.Total + (scan.Current ? ' \u2014 ' + scan.Current : '');
        else if (scan.State === 'Idle')
            text = 'No scan has run since the server started.';
        else
            text = scan.State + ' \u00B7 ' + scan.Scope + ' \u00B7 ' + scan.Done + ' of ' + scan.Total + ' \u00B7 ' + when(scan.Finished) +
                (scan.Message ? ' \u00B7 ' + scan.Message : '');
        view.querySelector('#ecScanState').textContent = text;

        var progress = view.querySelector('#ecProgress');
        progress.classList.toggle('hide', !running);
        progress.value = scan.Total ? 100 * scan.Done / scan.Total : 0;
        view.querySelector('#ecCancel').classList.toggle('hide', !running);
        view.querySelector('#ecScanAll').disabled = running;
        var failures = view.querySelector('#ecFailures');
        failures.textContent = '';
        (scan.Failures || []).slice(0, 10).forEach(function (line) { failures.appendChild(element('div', '', line)); });
        if (scan.FailureCount > 10) failures.appendChild(element('div', '', 'and ' + (scan.FailureCount - 10) + ' more.'));
    };

    // Green: a full scan finished in the last day. Orange: none did. Red: nothing is scheduled.
    View.prototype.renderScanPanel = function (data) {
        var scan = data.Scan;
        var last = data.LastFullScan ? new Date(data.LastFullScan) : null;
        var recent = last && Date.now() - last.getTime() < 24 * 60 * 60 * 1000;
        var lastText = last ? 'Last full scan ' + when(data.LastFullScan) + '.' : 'No full scan has completed yet.';
        var level, text;
        if (scan.State === 'Running') {
            level = 'running';
            text = 'Scanning: ' + scan.Done + ' of ' + scan.Total + '. ' + lastText;
        } else if (data.ScheduleProblem) {
            level = 'error';
            text = 'No scheduled scan. ' + data.ScheduleProblem + ' ' + lastText;
        } else if (scan.State === 'Failed') {
            level = 'warning';
            text = 'The last scan failed: ' + scan.Message + ' ' + lastText;
        } else if (data.ScanNeeded && last) {
            level = 'warning';
            text = 'Settings changed. Run a scan to apply them. ' + lastText;
        } else if (recent) {
            level = 'success';
            text = lastText;
        } else {
            level = 'warning';
            text = last ? 'No full scan in the last 24 hours. ' + lastText : lastText;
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
        var view = this.view;
        var filter = view.querySelector('#ecFilter').value;
        var search = view.querySelector('#ecSearch').value.trim().toLowerCase();
        var all = this.data.Series || [];
        var shown = all.filter(function (s) {
            if (search && (s.Name || '').toLowerCase().indexOf(search) < 0) return false;
            if (filter === 'missing') return s.Missing > 0;
            if (filter === 'upcoming') return s.Upcoming > 0;
            if (filter === 'unknown') return isUncertain(s);
            if (filter === 'attention') return needsAttention(s);
            if (filter === 'complete') return s.State === 'Complete' && !isStale(s);
            return true;
        });
        shown.sort(function (a, b) {
            return (b.Missing > 0) - (a.Missing > 0) || (a.Name || '').localeCompare(b.Name || '');
        });

        view.querySelector('#ecAttentionOption').textContent = 'Needs attention (' + all.filter(needsAttention).length + ')';
        var key = JSON.stringify([shown, this.data.HiddenBadges, this.data.TvMazeIds, this.suggestions, this.manual, this.locked]);
        if (!force && key === this.lastRender) return;
        this.lastRender = key;

        var missing = all.filter(function (s) { return s.Missing > 0; }).length;
        var uncertain = all.filter(isUncertain).length;
        var visible = Math.min(shown.length, this.limit);
        view.querySelector('#ecSummary').textContent = visible + ' of ' + all.length + ' series shown; ' +
            missing + ' with missing episodes, ' + uncertain + ' unknown or stale.';
        view.querySelector('#ecMore').classList.toggle('hide', shown.length <= this.limit);

        var container = view.querySelector('#ecSeries');
        var open = {};
        container.querySelectorAll('details[open]').forEach(function (d) { open[d.dataset.id] = true; });
        // Redrawing must not take the cursor out of an ID being typed.
        var typing = container.contains(document.activeElement) ? document.activeElement.dataset.manual : null;
        container.textContent = '';
        var self = this;
        shown.slice(0, this.limit).forEach(function (s) { container.appendChild(seriesCard(self, s, !!open[s.ItemId])); });
        var field = typing && container.querySelector('input[data-manual="' + typing + '"]');
        if (field) field.focus();
        if (!shown.length)
            container.appendChild(element('div', 'ecNote', search ? 'No matching series in this view.' : emptyMessages[all.length ? filter : 'all']));
    };

    return View;
});
