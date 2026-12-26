import WeatherWidget from '@/components/Wigets/Weather/WeatherWidget.vue'
import TelegramWidget from '@/components/Wigets/Telegram/TelegramWidget.vue'
import EventsWidget from '@/components/Wigets/Event/EventsWidget.vue'
import EmailWidget from '@/components/Wigets/Email/EmailWidget.vue'
import CryptoWidget from '@/components/Wigets/Crypto/CryptoWidget.vue'
import HackerNewsWidget from '@/components/Wigets/HackerNews/HackerNewsWidget.vue'
import CalculatorWidget from '@/components/Wigets/Calculator/CalculatorWidget.vue'
import FiatWidget from '@/components/Wigets/Fiat/FiatWidget.vue'
import RemindersWidget from '@/components/Wigets/Reminder/RemindersWidget.vue'
import MonitoringWidget from '@/components/Wigets/Monitoring/MonitoringWidget.vue'
import UserStatusWidget from '@/components/Wigets/UserStatus/UserStatusWidget.vue'
import TimeTrackingWidget from '@/components/Wigets/TimeTracker/TimeTrackingWidget.vue'
import PodcastWidget from '@/components/Wigets/Podcast/PodcastWidget.vue'
import DndCharacterWidget from '@/components/Wigets/DndCharacter/DndCharacterWidget.vue' 
import DndCatalogWidget from '@/components/Wigets/DndCatalog/DndCatalogWidget.vue'
import RedmineTasksWidget from '@/components/Wigets/Redmine/RedmineTasksWidget.vue'
import RedmineHoursWidget from '@/components/Wigets/Redmine/RedmineHoursWidget.vue'
import RedmineRefsWidget from '@/components/Wigets/Redmine/RedmineRefsWidget.vue'

export const widgetRegistry = {
    // Alt + W
    weather: { comp: WeatherWidget, name: 'WEATHER', icon: '🌤', shortcut: 'KeyW', keyChar: 'W' },
    
    // Alt + T
    telegram: { comp: TelegramWidget, name: 'TELEGRAM', icon: '✈️', shortcut: 'KeyT', keyChar: 'T' },
    
    // Alt + E
    events: { comp: EventsWidget, name: 'EVENTS', icon: '📅', shortcut: 'KeyE', keyChar: 'E' },
    
    // Alt + M (Mail)
    email: { comp: EmailWidget, name: 'EMAIL', icon: '✉️', shortcut: 'KeyM', keyChar: 'M' },
    
    // Alt + B (Blockchain/Bitcoin) - C занято калькулятором
    crypto: { comp: CryptoWidget, name: 'CRYPTO', icon: '💰', shortcut: 'KeyB', keyChar: 'B' },
    
    // Alt + N (News)
    hackernews: { comp: HackerNewsWidget, name: 'NEWS', icon: 'Y', shortcut: 'KeyN', keyChar: 'N' },
    
    // Alt + C
    calculator: { comp: CalculatorWidget, name: 'CALC', icon: '🧮', shortcut: 'KeyC', keyChar: 'C' },
    
    // Alt + F
    fiat: { comp: FiatWidget, name: 'FOREX', icon: '💱', shortcut: 'KeyF', keyChar: 'F' },

    // Alt + R
    reminders: { comp: RemindersWidget, name: 'REMINDERS', icon: '🔔', shortcut: 'KeyR', keyChar: 'R'},

    // Alt + M 
    monitoring: { comp: MonitoringWidget, name: 'MONITORING', icon: '📡', shortcut: 'KeyU', keyChar: 'U' },

    // Alt + P
    userstatus: { comp: UserStatusWidget, name: 'TEAM_STATUS', icon: '👥', shortcut: 'KeyP', keyChar: 'P' },

    // Alt + K (Time Tracker)
    timetracking: { comp: TimeTrackingWidget, name: 'TIME_TRACKER', icon: '⏱️', shortcut: 'KeyK', keyChar: 'K' },

    podcast: {  comp: PodcastWidget, name: 'AI_PODCAST', icon: '🎙️', shortcut: 'KeyO', keyChar: 'O' },
    
    // Alt + D
    dndsheet: { comp: DndCharacterWidget, name: 'DND_CHARACTER', icon: '🐉', shortcut: 'KeyD', keyChar: 'D' },

    // Alt + G (Global Catalog) 
    dndcatalog: { comp: DndCatalogWidget, name: 'DND_CATALOG', icon: '📚', shortcut: 'KeyG', keyChar: 'G' },

    // Alt + J  
    redmine_tasks: { comp: RedmineTasksWidget, name: 'REDMINE_TASKS', icon: '🐞', shortcut: 'KeyJ', keyChar: 'J' },

    // Alt + H  
    redmine_hours: { comp: RedmineHoursWidget, name: 'REDMINE_HOURS', icon: '⏳', shortcut: 'KeyH', keyChar: 'H' },

    // Alt + L
    redmine_refs: { comp: RedmineRefsWidget, name: 'REDMINE_REFS', icon: '🗂️', shortcut: 'KeyL', keyChar: 'L' },
}