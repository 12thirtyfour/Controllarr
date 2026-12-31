import { ExtendedKeyboardEvent } from 'mousetrap';
import React, {
  FormEvent,
  KeyboardEvent,
  SyntheticEvent,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import Autosuggest, {
  RenderSuggestionsContainerParams,
} from 'react-autosuggest';
import { useNavigate } from 'react-router-dom';
import { useDebouncedCallback } from 'use-debounce';
import Icon from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import GameDetailsModal from 'Game/GameDetailsModal';
import gameEntities from 'Game/gameEntities';
import useKeyboardShortcuts from 'Helpers/Hooks/useKeyboardShortcuts';
import { icons } from 'Helpers/Props';
import Series from 'Platform/Platform';
import usePlatform from 'Platform/usePlatform';
import formatSeason from 'Region/formatRegion';
import { Tag, useTagList } from 'Tags/useTags';
import fetchJson from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import getQueryString from 'Utilities/Fetch/getQueryString';
import translate from 'Utilities/String/translate';
import PlatformSearchResult from './PlatformSearchResult';
import styles from './PlatformSearchInput.module.css';

const ADD_NEW_TYPE = 'addNew';

interface Match {
  key: string;
  refIndex: number;
}

interface AddNewPlatformSuggestion {
  type: 'addNew';
  title: string;
}

export interface SuggestedSeries
  extends Pick<
    Series,
    | 'title'
    | 'titleSlug'
    | 'sortTitle'
    | 'images'
    | 'alternateTitles'
    | 'translations'
    | 'catalogId'
  > {
  firstCharacter: string;
  tags: Tag[];
}

interface SeriesSuggestion {
  title: string;
  indices: number[];
  item: SuggestedSeries;
  matches: Match[];
  refIndex: number;
}

interface GameQuickSearchItem {
  id: number;
  platformId: number;
  platformTitle: string;
  platformSlug: string;
  title: string;
  regionNumber: number;
  hasFile: boolean;
  romFileId: number;
  monitored: boolean;
}

interface GameSuggestion {
  type: 'game';
  title: string;
  game: GameQuickSearchItem;
}

type AnySuggestion =
  | SeriesSuggestion
  | GameSuggestion
  | AddNewPlatformSuggestion;

interface Section {
  title: string;
  loading?: boolean;
  suggestions: AnySuggestion[];
}

function usePlatformSuggestions(tagList: ReadonlyArray<Tag>) {
  const { data: allSeries = [] } = usePlatform();

  return useMemo(() => {
    return allSeries.map((series): SuggestedSeries => {
      const {
        title,
        titleSlug,
        sortTitle,
        images,
        alternateTitles = [],
        translations = [],
        catalogId,
        tags = [],
      } = series;

      return {
        title,
        titleSlug,
        sortTitle,
        images,
        alternateTitles,
        translations,
        catalogId,
        firstCharacter: title.charAt(0).toLowerCase(),
        tags: tags.reduce<Tag[]>((acc, id) => {
          const matchingTag = tagList.find((tag) => tag.id === id);

          if (matchingTag) {
            acc.push(matchingTag);
          }

          return acc;
        }, []),
      };
    });
  }, [allSeries, tagList]);
}

function PlatformSearchInput() {
  const tagList = useTagList();
  const series = usePlatformSuggestions(tagList);
  const navigate = useNavigate();
  const { bindShortcut, unbindShortcut } = useKeyboardShortcuts();

  const [value, setValue] = useState('');
  const [requestLoading, setRequestLoading] = useState(false);
  const [suggestions, setSuggestions] = useState<SeriesSuggestion[]>([]);
  const [gameSuggestions, setGameSuggestions] = useState<GameSuggestion[]>([]);
  const [gameSearchLoading, setGameSearchLoading] = useState(false);
  const [selectedGameModal, setSelectedGameModal] =
    useState<GameQuickSearchItem | null>(null);

  const autosuggestRef = useRef<Autosuggest>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const worker = useRef<Worker | null>(null);
  const isLoading = useRef(false);
  const requestValue = useRef<string | null>(null);
  const gameSearchAbort = useRef<AbortController | null>(null);

  const suggestionGroups = useMemo(() => {
    const result: Section[] = [];

    if (suggestions.length || isLoading.current) {
      result.push({
        title: translate('ExistingPlatform'),
        loading: isLoading.current,
        suggestions,
      });
    }

    if (gameSuggestions.length || gameSearchLoading) {
      result.push({
        title: 'Games',
        loading: gameSearchLoading,
        suggestions: gameSuggestions,
      });
    }

    result.push({
      title: translate('AddNewPlatform'),
      suggestions: [
        {
          type: ADD_NEW_TYPE,
          title: value,
        },
      ],
    });

    return result;
  }, [suggestions, gameSuggestions, gameSearchLoading, value]);

  const handleSuggestionsReceived = useCallback(
    (message: { data: { value: string; suggestions: SeriesSuggestion[] } }) => {
      const { value, suggestions } = message.data;

      if (!isLoading.current) {
        requestValue.current = null;
        setRequestLoading(false);
      } else if (value === requestValue.current) {
        setSuggestions(suggestions);
        requestValue.current = null;
        setRequestLoading(false);
        isLoading.current = false;
      } else {
        setSuggestions(suggestions);
        setRequestLoading(true);

        worker.current?.postMessage({ value: requestValue.current });
      }
    },
    []
  );

  const requestGameSuggestions = useDebouncedCallback(async (term: string) => {
    const trimmed = term.trim();

    if (trimmed.length < 2) {
      setGameSuggestions([]);
      setGameSearchLoading(false);
      return;
    }

    gameSearchAbort.current?.abort();
    const controller = new AbortController();
    gameSearchAbort.current = controller;
    setGameSearchLoading(true);

    try {
      const items = await fetchJson<GameQuickSearchItem[], unknown>({
        path:
          getQueryPath('/game/search') +
          getQueryString({ term: trimmed, limit: 12 }),
        headers: {
          'X-Api-Key': window.Controllarr.apiKey,
          'X-Controllarr-Client': 'Controllarr',
        },
        signal: controller.signal,
      });

      if (!controller.signal.aborted) {
        setGameSuggestions(
          (items ?? []).map((game) => ({
            type: 'game',
            title: game.title,
            game,
          }))
        );
        setGameSearchLoading(false);
      }
    } catch {
      if (!controller.signal.aborted) {
        setGameSuggestions([]);
        setGameSearchLoading(false);
      }
    }
  }, 250);

  const requestSuggestions = useDebouncedCallback((value: string) => {
    if (!isLoading.current) {
      return;
    }

    requestValue.current = value;
    setRequestLoading(true);

    if (!requestLoading) {
      worker.current?.postMessage({ value });
    }
  }, 250);

  const reset = useCallback(() => {
    setValue('');
    setSuggestions([]);
    setGameSuggestions([]);
    setGameSearchLoading(false);
    gameSearchAbort.current?.abort();
    isLoading.current = false;
  }, []);

  const focusInput = useCallback((event: ExtendedKeyboardEvent) => {
    event.preventDefault();
    inputRef.current?.focus();
  }, []);

  const getSectionSuggestions = useCallback((section: Section) => {
    return section.suggestions;
  }, []);

  const renderSectionTitle = useCallback((section: Section) => {
    return (
      <div className={styles.sectionTitle}>
        {section.title}

        {section.loading && (
          <LoadingIndicator
            className={styles.loading}
            rippleClassName={styles.ripple}
            size={20}
          />
        )}
      </div>
    );
  }, []);

  const renderSuggestionsContainer = useCallback(
    ({ containerProps, children }: RenderSuggestionsContainerParams) => {
      const { key, ...otherContainerProps } = containerProps;

      return (
        <div className={children ? styles.dropdown : undefined}>
          <div key={key} {...otherContainerProps}>
            {children}
          </div>
        </div>
      );
    },
    []
  );

  const getSuggestionValue = useCallback(({ title }: { title: string }) => {
    return title;
  }, []);

  const handlePlayGameClick = useCallback(
    (event: React.MouseEvent, game: GameQuickSearchItem) => {
      event.preventDefault();
      event.stopPropagation();

      const params = new URLSearchParams({
        gameId: String(game.id),
      });

      if (game.romFileId > 0) {
        params.set('romFileId', String(game.romFileId));
      }

      if (game.platformTitle) {
        params.set('platform', game.platformTitle);
      }

      inputRef.current?.blur();
      reset();
      navigate(`/webplayer?${params.toString()}`);
    },
    [navigate, reset]
  );

  const handlePlayGameMouseDown = useCallback((e: React.MouseEvent) => {
    e.preventDefault();
  }, []);

  const handlePlayGameButtonClick = useCallback(
    (e: React.MouseEvent<HTMLButtonElement>) => {
      const gameId = Number(e.currentTarget.dataset.gameId);
      const romFileId = Number(e.currentTarget.dataset.romFileId);
      const platformTitle = e.currentTarget.dataset.platformTitle ?? '';

      if (Number.isFinite(gameId) && Number.isFinite(romFileId)) {
        handlePlayGameClick(e, {
          id: gameId,
          romFileId,
          platformTitle,
        } as GameQuickSearchItem);
      }
    },
    [handlePlayGameClick]
  );

  const handleGameModalClose = useCallback(() => {
    setSelectedGameModal(null);
  }, []);

  const renderSuggestion = useCallback(
    (item: AnySuggestion, { query }: { query: string }) => {
      if ('type' in item && item.type === ADD_NEW_TYPE) {
        return (
          <div className={styles.addNewPlatformSuggestion}>
            {translate('SearchForQuery', { query })}
          </div>
        );
      }

      if ('type' in item && item.type === 'game') {
        const { game } = item;
        const regionLabel = formatSeason(
          game.regionNumber,
          false,
          game.platformSlug
        );

        return (
          <div className={styles.gameSuggestion}>
            <div className={styles.gameSuggestionInfo}>
              <div className={styles.gameSuggestionTitle}>{game.title}</div>
              <div className={styles.gameSuggestionMeta}>
                {game.platformTitle} • {regionLabel}
                {game.hasFile ? ' • Downloaded' : ''}
              </div>
            </div>

            {game.hasFile && game.romFileId > 0 ? (
              <button
                type="button"
                className={styles.gamePlayButton}
                title="Play in Web Player"
                data-game-id={game.id}
                data-rom-file-id={game.romFileId}
                data-platform-title={game.platformTitle ?? ''}
                onMouseDown={handlePlayGameMouseDown}
                onClick={handlePlayGameButtonClick}
              >
                <Icon name={icons.QUICK} size={10} />
                Play
              </button>
            ) : null}
          </div>
        );
      }

      const seriesSuggestion = item as SeriesSuggestion;
      return (
        <PlatformSearchResult
          {...seriesSuggestion.item}
          match={seriesSuggestion.matches[0]}
        />
      );
    },
    [handlePlayGameButtonClick, handlePlayGameMouseDown]
  );

  const handleChange = useCallback(
    (
      _event: FormEvent<HTMLElement>,
      {
        newValue,
        method,
      }: {
        newValue: string;
        method: 'down' | 'up' | 'escape' | 'enter' | 'click' | 'type';
      }
    ) => {
      if (method === 'up' || method === 'down') {
        return;
      }

      setValue(newValue);
    },
    []
  );

  const handleKeyDown = useCallback(
    (event: KeyboardEvent<HTMLElement>) => {
      if (event.shiftKey || event.altKey || event.ctrlKey) {
        return;
      }

      if (event.key === 'Escape') {
        reset();
        return;
      }

      if (event.key !== 'Tab' && event.key !== 'Enter') {
        return;
      }

      if (!autosuggestRef.current) {
        return;
      }

      if (!inputRef.current?.value) {
        return;
      }

      const { highlightedSectionIndex, highlightedSuggestionIndex } =
        autosuggestRef.current.state;

      const activeSection =
        highlightedSectionIndex != null
          ? suggestionGroups[highlightedSectionIndex]
          : suggestionGroups[0];

      const selectedSuggestion =
        activeSection && highlightedSuggestionIndex != null
          ? activeSection.suggestions[highlightedSuggestionIndex]
          : suggestions[0] ?? gameSuggestions[0];

      if (
        !selectedSuggestion ||
        ('type' in selectedSuggestion &&
          selectedSuggestion.type === ADD_NEW_TYPE)
      ) {
        navigate(`/add/new?term=${encodeURIComponent(value)}`);
        inputRef.current?.blur();
        reset();
        return;
      }

      if ('type' in selectedSuggestion && selectedSuggestion.type === 'game') {
        setSelectedGameModal(selectedSuggestion.game);
        inputRef.current?.blur();
        reset();
        return;
      }

      navigate(
        `/platforms/${(selectedSuggestion as SeriesSuggestion).item.titleSlug}`
      );
      inputRef.current?.blur();
      reset();
    },
    [value, suggestionGroups, suggestions, gameSuggestions, navigate, reset]
  );

  const handleBlur = useCallback(() => {
    reset();
  }, [reset]);

  const handleSuggestionsFetchRequested = useCallback(
    ({ value }: { value: string }) => {
      isLoading.current = true;

      requestSuggestions(value);
      requestGameSuggestions(value);
    },
    [requestSuggestions, requestGameSuggestions]
  );

  const handleSuggestionsClearRequested = useCallback(() => {
    setSuggestions([]);
    setGameSuggestions([]);
    setGameSearchLoading(false);
    isLoading.current = false;
  }, []);

  const handleSuggestionSelected = useCallback(
    (_event: SyntheticEvent, { suggestion }: { suggestion: AnySuggestion }) => {
      if ('type' in suggestion && suggestion.type === ADD_NEW_TYPE) {
        navigate(`/add/new?term=${encodeURIComponent(value)}`);
      } else if ('type' in suggestion && suggestion.type === 'game') {
        setValue('');
        setSelectedGameModal(suggestion.game);
      } else {
        setValue('');
        navigate(
          `/platforms/${(suggestion as SeriesSuggestion).item.titleSlug}`
        );
      }
    },
    [value, navigate]
  );

  const inputProps = {
    ref: inputRef,
    className: styles.input,
    name: 'seriesSearch',
    value,
    placeholder: `${translate('Search')} (Ctrl+K)`,
    autoComplete: 'off',
    spellCheck: false,
    onChange: handleChange,
    onKeyDown: handleKeyDown,
    onBlur: handleBlur,
  };

  const theme = {
    container: styles.container,
    suggestionsContainer: styles.seriesContainer,
    suggestionsList: styles.list,
    suggestion: styles.listItem,
    suggestionHighlighted: styles.highlighted,
  };

  useEffect(() => {
    worker.current = new Worker(new URL('./fuse.worker.ts', import.meta.url), {
      type: 'module',
    });

    return () => {
      if (worker.current) {
        worker.current.terminate();
        worker.current = null;
      }
    };
  }, []);

  useEffect(() => {
    worker.current?.postMessage({ series });
  }, [series]);

  useEffect(() => {
    worker.current?.addEventListener(
      'message',
      handleSuggestionsReceived,
      false
    );

    return () => {
      if (worker.current) {
        worker.current.removeEventListener(
          'message',
          handleSuggestionsReceived,
          false
        );
      }
    };
  }, [handleSuggestionsReceived]);

  useEffect(() => {
    bindShortcut('focusPlatformSearchInput', focusInput);
    bindShortcut('focusPlatformSearchInputSlash', focusInput);
    bindShortcut('focusPlatformSearchInputPalette', focusInput);

    return () => {
      unbindShortcut('focusPlatformSearchInput');
      unbindShortcut('focusPlatformSearchInputSlash');
      unbindShortcut('focusPlatformSearchInputPalette');
    };
  }, [bindShortcut, unbindShortcut, focusInput]);

  return (
    <div className={styles.wrapper}>
      <div className={styles.inputWrapper}>
        <Icon className={styles.searchIcon} name={icons.SEARCH} />

        <Autosuggest
          ref={autosuggestRef}
          inputProps={inputProps}
          theme={theme}
          focusInputOnSuggestionClick={false}
          multiSection={true}
          suggestions={suggestionGroups}
          getSectionSuggestions={getSectionSuggestions}
          renderSectionTitle={renderSectionTitle}
          renderSuggestionsContainer={renderSuggestionsContainer}
          getSuggestionValue={getSuggestionValue}
          renderSuggestion={renderSuggestion}
          onSuggestionSelected={handleSuggestionSelected}
          onSuggestionsFetchRequested={handleSuggestionsFetchRequested}
          onSuggestionsClearRequested={handleSuggestionsClearRequested}
        />
      </div>

      {selectedGameModal ? (
        <GameDetailsModal
          isOpen={true}
          gameId={selectedGameModal.id}
          gameEntity={gameEntities.EPISODES}
          platformId={selectedGameModal.platformId}
          gameTitle={selectedGameModal.title}
          showOpenSeriesButton={true}
          onModalClose={handleGameModalClose}
        />
      ) : null}
    </div>
  );
}

export default PlatformSearchInput;
