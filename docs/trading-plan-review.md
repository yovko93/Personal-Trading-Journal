# Trading Plan — ревю и план за опростяване

24 декември 2026 г. · Planning → Trading Plan · Преглед на `develop` при `06afdfa`

**Реализирано в приложението.** [Ръководството за Trading Plan](trading-plan.md#using-trading-plan) показва актуалния WPF екран. Следва първоначалното ревю с макетите и сравнение спрямо версия `06afdfa`. „Сега“ и „днес“ по-долу се отнасят за тази изходна версия. Всички изображения са с примерни данни.

## Проверка след реализацията

Превключвателят за [Opportunities](images/trading-plan/wpf-scenarios-dark.png) и [Stand aside](images/trading-plan/wpf-stand-aside-dark.png) е вдясно от заглавието **Session plan** и минава под него при тясна секция. При [три сценария](images/trading-plan/wpf-three-scenarios.png) има един списък за избор, една двойка Long и Short и един панел **Scenario details**. **Add Scenario** избира новия сценарий автоматично. **Delete** до него премахва само избрания сценарий от черновата. При преглед на Ready план **Edit** отваря работна чернова.

След обратната връзка **Remove** е отдясно на реда със Save и Cancel, а повторно натискане на **More** затваря менюто. Бутонът **•••** до Instrument отваря отделен ред за управление на инструментите. След успешен Save Draft полетата остават заключени до натискане на **Edit**. Маркирането като Ready и редакцията на принципи остават достъпни.

**History** показва по един план за дата и обхват. По-старите състояния се пазят вътрешно за Daily Review и Initial Risk. Връзка от Daily Review отваря конкретното състояние само за четене, без възможност за копиране. Това заменя предложението по-долу за избор на ревизии в History.

[Инструменти](images/trading-plan/wpf-instruments.png) · [Записана чернова](images/trading-plan/wpf-saved-draft.png) · [History](images/trading-plan/wpf-history.png) · [More в светла тема](images/trading-plan/wpf-more-light.png) · [More в тъмна тема](images/trading-plan/wpf-more-dark.png)

[Кратка форма](images/trading-plan/wpf-compact.png) · [Edit на втория принцип](images/trading-plan/wpf-edit-principle.png) · [Нов ден](images/trading-plan/wpf-no-plan.png) · [Stand aside](images/trading-plan/wpf-stand-aside.png) · [Ready](images/trading-plan/wpf-ready.png)

Снимките по тези връзки са от компилираното приложение с тестови данни. В **Opportunities** с един инструмент и един сценарий се виждат две полета за писане в плана. В **Stand aside** също са две, за фокус и причина. При повече инструменти се преглеждат Bias и тезата на всеки от тях.

| Действие | Преди | След промяната |
| --- | --- | --- |
| Първи инструмент | Отваряне на допълнителната секция, избор и Add | Избор от списъка Instrument |
| Първи Short сценарий | Add Scenario и промяна на посоката | Short |
| Подготвена чернова с промени | Save Draft и Mark as Ready | Save & Mark Ready |
| Поправка на принцип | Премахване и добавяне в края | Edit и Save на същия ред |

В теста за целия WPF екран с **два сценария** е измерена височината на съдържанието в зоната за превъртане. Размерите са в независими от резолюцията единици (DIP). В предишния пример списъкът с принципи е празен. В новия има три принципа и два парични лимита. Стойностите показват размера на формата при тези данни, без да измерват време за работа.

| Прозорец | Преди | След промяната |
| --- | ---: | ---: |
| 1586 × 1000, 96 DPI | 1284,8 | 536,0 |
| 1000 × 850, 240 DPI | 1749,6 | 1049,2 |

**Автоматизирани проверки.** За новия превключвател и преместването на Delete минаха 34 целеви теста в Release. Проверени са активният избор в двете теми, подравняването на бутоните, изтриването на избрания сценарий при затворени детайли и скриването на Delete при преглед.

При предходната обща проверка минаха всички 570 целеви теста в Release, без пропуснати случаи. Domain 91, Application 56, Infrastructure 114, Desktop 309. Проверени са превключването между сценарии за различни инструменти, запазването на отделните им полета, изборът на сценария с грешка и подреждането на бутоните при тесен прозорец. Обхватът включва също менюто More, редакцията при пълен списък от 1000 принципа и заключването на черновата след запис и презареждане. Тест за History потвърждава, че след 21 записа на Ready за една дата и сметка се показва само текущият план. Проверени са конфликт при запис, архив и възстановяване, Daily Review и Initial Risk. Използвани са тестови бази.

За да получите снимки и измервания, задайте `PTJ_BRIEF_RENDER_DIRECTORY` и `PTJ_PLAN_HISTORY_RENDER_DIRECTORY` към папка за резултатите преди изпълнение. Файловете с окончание `-draft.txt` са за два сценария, а `-compact.txt` е за един.

```powershell
dotnet test PersonalTradingJournal.sln --configuration Release --no-restore --filter "FullyQualifiedName~.TradingPlans.|FullyQualifiedName~TradeInitialRiskPlanTests|FullyQualifiedName~ReviewPreparationReaderTests|FullyQualifiedName~ReviewPreparationContractTests|FullyQualifiedName~PlaybookRetirementTests|FullyQualifiedName~.Rules.|FullyQualifiedName~SetupStatusCompatibilityTests|FullyQualifiedName~EntityActionResourceTests|FullyQualifiedName~NotebookLinkedNavigationTests"
```

## Как би изглеждал обичайният ден

При един инструмент и познати настройки потребителят преглежда сесията, инструмента и лимитите. Пише по едно изречение за **Today’s Focus** и **Market Thesis**, избира **Bias** и посока на сценария, после натиска **Save & Mark Ready**. Ако още обмисля плана, може да запази само чернова.

![Предложение за дневен план с две полета за писане, избор на посока и видими лимити](images/trading-plan/daily.png)

**Какво се печели.** При един избран инструмент и един сценарий днешната разгъната форма съдържа 18 полета за текст или числа. Само две от тях изискват текст за Ready. Предложението оставя тези две полета на основния екран. Останалите 16 се отварят при нужда. Броят не включва датата, валутата, глобалния списък и контролите за избор. Реалното време за попълване предстои да се измери.

| Полета в плана | Сега | По подразбиране в предложението |
| --- | ---: | --- |
| Today’s Focus и Market Thesis | 2 | 2 полета за писане |
| PDH, PDL, Asia High/Low, London High/Low | 6 | В Key levels за избрания инструмент |
| News & Restricted Times | 1 | В общите бележки за сесията |
| Име на сценария, IF, THEN, INVALID IF | 4 | В Scenario details |
| Условия за пропускане на сделка | 1 | В Scenario details, общи за плана |
| Risk / Trade, Daily Loss Limit, Max Trades, Stop After Losses | 4 | Видими стойности и Edit limits |

Двете полета не са ново изискване. [Проверката за Ready](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Domain/TradingPlans/TradingPlanReadiness.cs#L20-L44) изисква сесия, фокус и поне един инструмент. В **Opportunities** всеки инструмент трябва да има Bias и Market Thesis. За плана трябва поне един сценарий, а за всеки сценарий трябва посока. Структурно валидна, но непълна чернова може да се запише. За Ready се проверяват също записаната версия, валутата и свързаните данни.

## Къде се губи време

[Текущ екран при отваряне](images/trading-plan/current.png) · [Сценарии и лимити по-надолу](images/trading-plan/current-bottom.png)

При тестов прозорец 1586 × 1000 и 96 DPI страницата е висока 904 DIP, а съдържанието в скролиращата част е 1284,8 DIP. При 1000 × 850 и 240 DPI стойностите са 754,4 и 1749,6 DIP. Това е пример с два сценария и празен списък с принципи. Лентите с действия допълнително намаляват видимата площ. Долният кадър е от по-късна стъпка на теста с добавени снимки.

| Приоритет | Наблюдение | Предложение |
| --- | --- | --- |
| Висок | [Daily Trading Principles](../src/PersonalTradingJournal.Desktop/Views/TradingPlans/TradingPlanWorkspaceView.xaml) започва с празно поле. Има Add и ×. За поправка се налага изтриване и повторно въвеждане в края. | Първите три принципа се четат директно. Всеки има Edit. Show all показва останалите. Add principle отваря поле само при нужда. |
| Висок | [Create Draft](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Infrastructure/TradingPlans/TradingPlanStore.cs#L139-L160) пренася и старата теза, нива, новини и намерение. Източникът може да е чернова отпреди дни. | Преди създаване показваме датата, статуса и какво ще се пренесе. Обичайният избор оставя дневните наблюдения празни. |
| Висок | [Добавянето на инструмент](../src/PersonalTradingJournal.Desktop/Views/TradingPlans/SessionPreparationSection.xaml) изисква отваряне на отделен списък, избор и Add. [Add Scenario](../src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/SessionPreparationViewModel.Scenarios.cs) задава Long автоматично. | Един избор на първи инструмент. Натискането на Long или Short създава първия сценарий с тази посока. След това същите бутони я сменят. Bias и посоката остават независими. |
| Висок | [Stand aside only](../src/PersonalTradingJournal.Desktop/Views/TradingPlans/ScenariosSection.xaml) е под сценария. При останал сценарий Ready се блокира, а [фокусът за Scenarios](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/Views/TradingPlans/TradingPlanWorkspaceView.xaml.cs#L62-L98) отива към Add Scenario и когато трябва да се премахне сценарий. | Изборът на намерение е най-горе. При конфликт показваме наличните сценарии и конкретните възможности за запазване или премахване. |
| Висок | [Mark as Ready](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/SessionPreparationViewModel.Lifecycle.cs#L21-L31) може да се натисне преди запис. [Проверката](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/SessionPreparationViewModel.RiskReadiness.cs#L42-L60) спира при незаписани промени и показва първата пречка. | Едно потребителско действие за запис и Ready. Показваме липсите до съответните полета. Запазваме самостоятелен Save Draft. |
| Среден | [Risk & Rules](../src/PersonalTradingJournal.Desktop/Views/TradingPlans/RiskReadinessSection.xaml) заема място с празни полета и технически действия. При зареждане [вече се проверяват връзките](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/TradingPlanWorkspaceViewModel.cs#L255-L261). | Показваме въведените лимити, валутата и броя правила. При промяна на източник показваме предупреждение и конкретно действие. Ръчните проверки остават в меню. |
| Среден | Delete Plan стои до Ready. Reload, Go, служебни съобщения и помощен текст присъстват в ежедневния поток. | Delete Plan с потвърждение и Reload отиват в More. Enter прилага ръчно въведена дата, а Go се показва само при промяна. Остават Today, календарът, смяната на сметка и предупреждението за незаписано. |

### Две проверки преди скриване на полета

Следните рискове се виждат по кода. Нужни са отделни тестове за възпроизвеждането им в WPF.

- **Грешна валута.** При `usd` вместо `USD` [HasValidationErrors](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/SessionPreparationViewModel.cs#L68-L70) става истина, но валутата липсва в [списъка с полета](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/SessionPreparationViewModel.cs#L109-L110). [Обработчикът за фокус](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/Views/TradingPlans/TradingPlanWorkspaceView.xaml.cs#L62-L89) излиза преди да стигне до Currency. При тест с единствена грешка във валутата курсорът трябва да попадне точно там.
- **Предупреждение при отваряне.** [Зареждането на източниците](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/TradingPlanWorkspaceViewModel.cs#L229-L237) предхожда [абонирането за съобщения](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/TradingPlanWorkspaceViewModel.cs#L263-L273). Общото „Session Brief loaded“ може да скрие проблем със свързано правило. Тестът трябва да отвори записана чернова след промяна на правило и да провери дали предупреждението се вижда преди първия опит за Ready.

## Edit за Daily Trading Principles

![Редакция на втория принцип с бутоните Save, Cancel и Remove](images/trading-plan/edit.png)

1. **Edit** отваря текста в същия ред. Останалите принципи се виждат. Само един ред се редактира в даден момент.
2. **Save** или **Enter** записва само принципа. **Cancel** или **Esc** възстановява предишния текст. Фокусът се връща на Edit за същия ред. **Remove** е отделно действие с потвърждение.
3. Краткият надпис „Shared across all dates and accounts“ показва обхвата. Редакцията работи без план, при Draft и при Ready. Не променя статуса на плана, запазените ревизии или оценките по Rules.
4. При грешка въведеният текст остава. Ако междувременно друг прозорец е променил или изтрил реда, показваме актуалната стойност или липсата на ред и запазваме предложената редакция за преглед. Без автоматичен повторен запис.

## Нов ден

![Предварителен преглед на настройките от 23 декември при създаване на план за 24 декември](images/trading-plan/start.png)

| Избор при Create Draft | Какво се попълва |
| --- | --- |
| **Previous settings** по подразбиране при подходящ предишен план | Сесия, инструменти, валута, лимити и връзки към правила. Фокусът, Bias, тезата, нивата, новините, сценариите и причината за Stand aside остават за днешния ден. |
| **Blank plan** | Само избраната дата, обхват и валута. При липса на източник това е единственият вариант. |
| **Copy previous plan** | Днешното поведение на Create Draft, включително текстовете и нивата. Без снимки, стари потвърждения или оттеглени връзки към Playbook. Ясна дата за проверка на старите данни. |

Източникът е най-близкият по-ранен неизтрит план за същия обхват. При налична записана работна чернова тя има предимство пред последната Ready ревизия. При **All Accounts** валутата е задължителна. Ако има разминаване във валутата, сумите остават за изричен преглед без автоматично превалутиране. Отварянето на дата не създава запис.

**History → Copy Forward** остава отделна операция от конкретна Ready ревизия. Тя вече пропуска нивата, Bias, тезата и новините, но запазва фокуса и сценариите. [Сравнение на двете съществуващи операции](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Domain/TradingPlans/TradingPlanContent.cs#L66-L79)

## Ден без търговия

![Stand aside с фокус, сесия, инструмент и причина](images/trading-plan/stand-aside.png)

При **Stand aside** остават сесия, инструмент, фокус и причина. Не се изискват Bias, теза или сценарий. При вече въведени сценарии **Cancel** запазва всичко, а **Remove & switch** премахва сценариите само от работната чернова след изрично потвърждение. Обикновеното условие „кога да пропусна сделка“ остава достъпно при Opportunities. То може да съществува заедно със сценарии.

## Ready, история и свързани екрани

![Обобщение на запазен план в тъмна тема, с отделни бутони Edit за принципите](images/trading-plan/ready.png)

- **Ready** показва попълнените данни като резюме с достъп до детайлите, снимките и връзката към Daily Review. **Start Draft / Edit** създава работна чернова и запазва предишната ревизия.
- **History** запазва филтрите, точните ревизии и връщането към започната чернова. Текущите глобални принципи не влизат в историческите данни. Съобщенията за променени правила остават видими и при свита секция.
- **Risk & Rules** показва и нулеви стойности. Празно и нула имат различен смисъл. [Initial Risk](https://github.com/yovko93/Personal-Trading-Journal/blob/06afdfad5e89adef663a259278f8f5030b1f4dbc/src/PersonalTradingJournal.Desktop/ViewModels/Trades/TradesViewModel.InitialRisk.cs#L267-L279) използва само положителен Risk / Trade в съответстваща валута. [Review](../src/PersonalTradingJournal.Application/TradingPlans/ReviewPlanEvidence.cs) използва ревизията, която е била Ready към момента на входа. Подходящ план за конкретната сметка има предимство пред общия.
- **Повече инструменти и сценарии** се добавят при нужда. При втори инструмент всеки сценарий показва символа си. Съществуващите роли, подредба, снимки по инструмент и времеви интервал остават достъпни. Превключването на инструмент съхранява и невалидните, още непоправени стойности.

## План за реализация

| Етап | Промяна | Критерий за приемане |
| --- | --- | --- |
| 1. Edit | Добавяне на `UpdateAsync(id, text, expectedVersion, cancellationToken)` към [договора](../src/PersonalTradingJournal.Application/TradingPlans/IDailyTradingPrincipleStore.cs) и [SQLite хранилището](../src/PersonalTradingJournal.Infrastructure/TradingPlans/DailyTradingPrincipleStore.cs). [Редакторът](../src/PersonalTradingJournal.Desktop/ViewModels/TradingPlans/DailyTradingPrinciplesViewModel.cs) държи отделно текста за поправка и за добавяне. | Запазени ID, позиция и дата на създаване. Непроменен текст не увеличава версията. Валидация за 1–500 знака и непразен текст. Редакция и при 1000 записа. Проверки за конфликт, отказ, двоен Enter и рестарт. Не се очаква миграция. |
| 2. Кратка форма | Пренареждане на [Session Preparation](../src/PersonalTradingJournal.Desktop/Views/TradingPlans/SessionPreparationSection.xaml), Scenarios и Risk & Rules върху същия редактор. Детайли при поискване. При тесен прозорец колоните се подреждат една под друга. | При един инструмент и един сценарий се виждат само две полета за писане в дневния план. Скрито поле с грешка се отваря и получава фокус, включително в друг инструмент. Валидни и невалидни стойности оцеляват при свиване. |
| 3. Бърз старт | Изричен избор при Create Draft. Зареждане на преглед без запис и повторна проверка на източника при създаване. Досегашният режим остава достъпен. | Проверки с липсващ, изтрит, променен и по-стар източник, работна чернова след Ready, различни сметки и валути. Новите настройки не пренасят остарели наблюдения. |
| 4. Запис и Ready | **Save & Mark Ready** първо проверява задължителните данни, после записва промените и използва върнатата версия за отделната операция Ready. При вече записана чернова изпълнява само Mark as Ready. | Ако записът пропадне, Ready не се изпълнява. При успешен запис и неуспешна втора стъпка остават записаната чернова и предишната Ready ревизия. Вижда се точната причина. Няма двойна ревизия или автоматично приемане на променена връзка. |
| 5. Проверка с реалния интерфейс | Сравнение на старата и новата форма за нов ден, повторна подготовка, Stand aside и промяна на принцип. Светла и тъмна тема, клавиатура, тесен прозорец и висок DPI. | Измерват се време до Ready, действия и грешки за едни и същи задачи. Проверяват се History, Daily Review, Initial Risk, връщане от Rules, архив и възстановяване. |

Етапи 1–4 са реализирани. За етап 5 има автоматизирани тестове на интерфейса и записите. Остава измерването на времето и грешките при работа с потребител. Няма задължителен чеклист или автоматично маркиране като Ready.

При сравнението започваме с празен план за една сметка и един инструмент. Броим избора от списък като едно действие. Целта е добавянето на първия инструмент да спадне от три действия на едно, първият Short сценарий от две на едно, а приключването на променена чернова от две на едно. Отделно измерваме повторен ден, когато сегашното копиране вече е попълнило много полета. Там е важно колко остарели стойности трябва да бъдат проверени или изчистени.

## Проверки на изходната версия и макетите

- Изпълнени са 336 теста за съществуващото поведение с 0 неуспешни и 0 пропуснати. Domain 77, Application 35, Infrastructure 56, Desktop 168. Командата от корена на хранилището при вече възстановени пакети е дадена по-долу.
- [SessionBriefCompositionTests](../tests/PersonalTradingJournal.Desktop.Tests/TradingPlans/SessionBriefCompositionTests.cs) са повторени с `PTJ_BRIEF_RENDER_DIRECTORY` за изображения на компилирания WPF екран. Четирите случая са включени в общия брой. Използвани са тестови данни.
- Новите изображения са от макет за един инструмент и един сценарий. В него са проверени редакция и отказ, добавяне и премахване на принцип, смяна на намерението, непопълнени полета, запазване на примерна ревизия, старт със същите настройки и ширини от 320 до 1080 пиксела. Макетът симулира запис в паметта. Той не проверява бъдещата реализация в WPF или SQLite.

```powershell
dotnet test PersonalTradingJournal.sln --configuration Release --no-restore --filter "FullyQualifiedName~.TradingPlans.|FullyQualifiedName~TradeInitialRiskPlanTests"
```
