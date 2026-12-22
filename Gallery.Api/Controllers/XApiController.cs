// Copyright 2022 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Gallery.Api.Data.Enumerations;
using Gallery.Api.Infrastructure.Authorization;
using Gallery.Api.Infrastructure.Exceptions;
using Gallery.Api.Services;
using Gallery.Api.ViewModels;
using Swashbuckle.AspNetCore.Annotations;

namespace Gallery.Api.Controllers
{
    public class XApiController : BaseController
    {
        private readonly IArticleService _articleService;
        private readonly ICardService _cardService;
        private readonly ICollectionService _collectionService;
        private readonly IExhibitService _exhibitService;
        private readonly ITeamService _teamService;
        private readonly IXApiService _xApiService;
        private readonly IGalleryAuthorizationService _authorizationService;

        public XApiController(
            IArticleService articleService,
            ICardService cardService,
            ICollectionService collectionService,
            IExhibitService exhibitService,
            ITeamService teamService,
            IXApiService xApiService,
            IGalleryAuthorizationService authorizationService)
        {
            _articleService = articleService;
            _cardService = cardService;
            _collectionService = collectionService;
            _exhibitService = exhibitService;
            _teamService = teamService;
            _xApiService = xApiService;
            _authorizationService = authorizationService;
        }


        /// <summary>
        /// Logs xAPI viewed statement for Card by id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="cardId">The id of the Card</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/viewed/exhibit/{exhibitId}/card/{cardId}")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "viewedCard")]
        public async Task<IActionResult> ViewCard(Guid exhibitId, Guid cardId, CancellationToken ct)
        {
            var exhibit = await GetReadableExhibitAsync(exhibitId, ct);
            var card = await _cardService.GetAsync(cardId, ct);
            if (card.CollectionId != exhibit.CollectionId)
                throw new EntityNotFoundException<Card>();

            var collection = await _collectionService.GetAsync(card.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.CardViewedAsync(card, exhibit, collection, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>
        /// Logs xAPI viewed statement for Wall by Exhibit id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/viewed/exhibit/{exhibitId}/wall")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "viewedExhibitWall")]
        public async Task<IActionResult> ViewExhibitWall(Guid exhibitId, CancellationToken ct)
        {
            var exhibit = await GetReadableExhibitAsync(exhibitId, ct);

            var collection = await _collectionService.GetAsync(exhibit.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ExhibitWallViewedAsync(exhibit, collection, ct))
                throw new Exception();

            return Ok();
        }


        /// <summary>
        /// Logs xAPI viewed statement for Archive by Exhibit id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/viewed/exhibit/{exhibitId}/archive")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "viewedExhibitArchive")]
        public async Task<IActionResult> ViewExhibitArchive(Guid exhibitId, CancellationToken ct)
        {
            var exhibit = await GetReadableExhibitAsync(exhibitId, ct);

            var collection = await _collectionService.GetAsync(exhibit.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ExhibitArchiveViewedAsync(exhibit, collection, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>
        /// Logs xAPI viewed statement for Article by id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="articleId">The id of the Article</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/viewed/exhibit/{exhibitId}/article/{articleId}")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "viewedArticle")]
        public async Task<IActionResult> ViewArticle(Guid exhibitId, Guid articleId, CancellationToken ct)
        {
            var exhibit = await GetReadableExhibitAsync(exhibitId, ct);
            var article = await GetExhibitArticleAsync(exhibit, articleId, ct);
            var card = await _cardService.GetAsync(article.CardId.Value, ct);
            var collection = await _collectionService.GetAsync(article.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ArticleViewedAsync(exhibit, article, card, collection, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>
        /// Logs xAPI previewed statement for Article by id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="articleId">The id of the Article</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/previewed/exhibit/{exhibitId}/article/{articleId}")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "previewedArticle")]
        public async Task<IActionResult> PreiewedArticle(Guid exhibitId, Guid articleId, CancellationToken ct)
        {
            var exhibit = await GetReadableExhibitAsync(exhibitId, ct);
            var article = await GetExhibitArticleAsync(exhibit, articleId, ct);
            var card = await _cardService.GetAsync(article.CardId.Value, ct);
            var collection = await _collectionService.GetAsync(article.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ArticlePreviewedAsync(exhibit, article, card, collection, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>
        /// Logs xAPI observed statement for Wall by Exhibit id and Team  id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="teamId">The id of the Team</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/observed/exhibit/{exhibitId}/team/{teamId}/wall")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "observedExhibitWall")]
        public async Task<IActionResult> ObservedExhibitWall(Guid exhibitId, Guid teamId, CancellationToken ct)
        {
            var team = await GetObservableTeamAsync(exhibitId, teamId, ct);
            var exhibit = await _exhibitService.GetAsync(exhibitId, false, ct);
            if (exhibit == null)
                throw new EntityNotFoundException<Exhibit>();

            var collection = await _collectionService.GetAsync(exhibit.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ExhibitWallObservedAsync(exhibit, collection, team, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>
        /// Logs xAPI observed statement for Archive by Exhibit id and Team id
        /// </summary>
        /// <remarks>
        /// Returns status
        /// </remarks>
        /// <param name="exhibitId">The id of the Exhibit</param>
        /// <param name="teamId">The id of the Team</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("xapi/observed/exhibit/{exhibitId}/team/{teamId}/archive")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "observedExhibitArchive")]
        public async Task<IActionResult> ObservedExhibitArchive(Guid exhibitId, Guid teamId, CancellationToken ct)
        {
            var team = await GetObservableTeamAsync(exhibitId, teamId, ct);
            var exhibit = await _exhibitService.GetAsync(exhibitId, false, ct);
            if (exhibit == null)
                throw new EntityNotFoundException<Exhibit>();

            var collection = await _collectionService.GetAsync(exhibit.CollectionId, ct);
            if (collection == null)
                throw new EntityNotFoundException<Collection>();

            if (!await _xApiService.ExhibitArchiveObservedAsync(exhibit, collection, team, ct))
                throw new Exception();

            return Ok();
        }

        /// <summary>Gets an exhibit under the rule for reading one, so a caller can only record activity in an exhibit they can open.</summary>
        private async Task<Exhibit> GetReadableExhibitAsync(Guid exhibitId, CancellationToken ct)
        {
            var canView = await _authorizationService.AuthorizeAsync<Exhibit>(exhibitId, [SystemPermission.ViewExhibits], [ExhibitPermission.ViewExhibit], ct);

            // without the permission, the service requires the caller to be on a team in the exhibit
            return await _exhibitService.GetAsync(exhibitId, !canView, ct)
                ?? throw new EntityNotFoundException<Exhibit>();
        }

        /// <summary>Gets an article that is shown in the exhibit: one from its collection that was not posted in another exhibit.</summary>
        private async Task<Article> GetExhibitArticleAsync(Exhibit exhibit, Guid articleId, CancellationToken ct)
        {
            var article = await _articleService.GetAsync(articleId, ct);
            if (article.CollectionId != exhibit.CollectionId || (article.ExhibitId != null && article.ExhibitId != exhibit.Id))
                throw new EntityNotFoundException<Article>();

            return article;
        }

        /// <summary>
        /// Gets a team of the exhibit for a caller who watches it: a member, an observer in the exhibit, or a holder of
        /// ViewExhibits. Editing the exhibit opens its teams, but doesn't record activity in them.
        /// </summary>
        private async Task<Team> GetObservableTeamAsync(Guid exhibitId, Guid teamId, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync([SystemPermission.ViewExhibits], ct) &&
                !_authorizationService.GetTeamPermissions(teamId).Any(x => x.Permissions.Contains(TeamPermission.ViewTeam)))
                throw new ForbiddenException();

            var team = await _teamService.GetAsync(teamId, ct);
            if (team.ExhibitId != exhibitId)
                throw new EntityNotFoundException<Team>();

            return team;
        }
    }
}
