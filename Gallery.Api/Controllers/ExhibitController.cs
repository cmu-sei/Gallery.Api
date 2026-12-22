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
using Gallery.Api.Infrastructure.Extensions;
using Gallery.Api.Infrastructure.Exceptions;
using Gallery.Api.Services;
using Gallery.Api.ViewModels;
using Swashbuckle.AspNetCore.Annotations;

namespace Gallery.Api.Controllers
{
    public class ExhibitController : BaseController
    {
        private readonly IExhibitService _exhibitService;
        private readonly IGalleryAuthorizationService _authorizationService;

        public ExhibitController(IExhibitService exhibitService, IGalleryAuthorizationService authorizationService)
        {
            _exhibitService = exhibitService;
            _authorizationService = authorizationService;
        }

        /// <summary>
        /// Gets Exhibits
        /// </summary>
        /// <remarks>
        /// Returns a list of Exhibits.
        /// </remarks>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("exhibits")]
        [ProducesResponseType(typeof(IEnumerable<Exhibit>), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getExhibits")]
        public async Task<IActionResult> Get(CancellationToken ct)
        {
            var canViewAll = await _authorizationService.AuthorizeAsync([SystemPermission.ViewExhibits], ct);
            IEnumerable<Exhibit> list = await _exhibitService.GetAsync(canViewAll, ct);
            // add this user's permissions for each exhibit
            AddPermissions(list);

            return Ok(list);
        }

        /// <summary>
        /// Get My Exhibits
        /// </summary>
        /// <remarks>
        /// Returns a list of Exhibits.
        /// </remarks>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("my-exhibits")]
        [ProducesResponseType(typeof(IEnumerable<Exhibit>), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getMyExhibits")]
        public async Task<IActionResult> GetMine(CancellationToken ct)
        {
            var list = await _exhibitService.GetMineAsync(ct);
            // add this user's permissions for each exhibit
            AddPermissions(list);

            return Ok(list);
        }

        /// <summary>
        /// Get User Exhibits
        /// </summary>
        /// <remarks>
        /// Returns a list of Exhibits.
        /// </remarks>
        /// <param name="userId"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("users/{userId}/exhibits")]
        [ProducesResponseType(typeof(IEnumerable<Exhibit>), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getUserExhibits")]
        public async Task<IActionResult> GetUserExhibits(Guid userId, CancellationToken ct)
        {
            if (userId != User.GetId() && !await _authorizationService.AuthorizeAsync([SystemPermission.ViewExhibits], ct))
                throw new ForbiddenException();

            var list = await _exhibitService.GetUserExhibitsAsync(userId, ct);
            // add this user's permissions for each exhibit
            AddPermissions(list);

            return Ok(list);
        }

        /// <summary>
        /// Gets Exhibits for a Collection
        /// </summary>
        /// <remarks>
        /// Returns a list of Exhibits based on the collection ID
        /// </remarks>
        /// <param name="collectionId">The id of the Collection</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("collections/{collectionId}/exhibits")]
        [ProducesResponseType(typeof(IEnumerable<Exhibit>), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getCollectionExhibits")]
        public async Task<IActionResult> GetByCollection(Guid collectionId, CancellationToken ct)
        {
            var canViewAll =
                await _authorizationService.AuthorizeAsync([SystemPermission.ViewExhibits], ct) ||
                await _authorizationService.AuthorizeAsync<Collection>(collectionId, [SystemPermission.ManageCollections], [CollectionPermission.ManageCollection], ct);
            var list = await _exhibitService.GetByCollectionAsync(collectionId, canViewAll, ct);
            // add this user's permissions for each exhibit
            AddPermissions(list);

            return Ok(list);
        }

        /// <summary>
        /// Gets User's Exhibits for a Collection
        /// </summary>
        /// <remarks>
        /// Returns a list of Exhibits based on the user and collection ID
        /// </remarks>
        /// <param name="collectionId">The id of the Collection</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("collections/{collectionId}/my-exhibits")]
        [ProducesResponseType(typeof(IEnumerable<Exhibit>), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getMyCollectionExhibits")]
        public async Task<IActionResult> GetMineByCollection(Guid collectionId, CancellationToken ct)
        {
            var list = await _exhibitService.GetMineByCollectionAsync(collectionId, ct);
            return Ok(list);
        }

        /// <summary>
        /// Gets a specific Exhibit by id
        /// </summary>
        /// <remarks>
        /// Returns the Exhibit with the id specified
        /// </remarks>
        /// <param name="id">The id of the Exhibit</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("exhibits/{id}")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "getExhibit")]
        public async Task<IActionResult> Get(Guid id, CancellationToken ct)
        {
            var checkTeamMembership = false;
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ViewExhibits], [ExhibitPermission.ViewExhibit], ct))
                checkTeamMembership = true;

            var exhibit = await _exhibitService.GetAsync(id, checkTeamMembership, ct);

            if (exhibit == null)
                throw new EntityNotFoundException<Exhibit>();

            return Ok(exhibit);
        }

        /// <summary>
        /// Creates a new Exhibit
        /// </summary>
        /// <remarks>
        /// Creates a new Exhibit with the attributes specified
        /// <para />
        /// Requires the CreateExhibits permission, and either the ViewCollections permission or ViewCollection on the Collection
        /// </remarks>
        /// <param name="exhibit">The data used to create the Exhibit</param>
        /// <param name="ct"></param>
        [HttpPost("exhibits")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.Created)]
        [SwaggerOperation(OperationId = "createExhibit")]
        public async Task<IActionResult> Create([FromBody] ExhibitCreate exhibit, CancellationToken ct)
        {
            // the creator becomes the exhibit's Manager and can read the collection through it
            if (!await _authorizationService.AuthorizeAsync([SystemPermission.CreateExhibits], ct) ||
                !await _authorizationService.AuthorizeAsync<Collection>(exhibit.CollectionId, [SystemPermission.ViewCollections], [CollectionPermission.ViewCollection], ct))
                throw new ForbiddenException();

            var createdExhibit = await _exhibitService.CreateAsync(exhibit, ct);
            return CreatedAtAction(nameof(this.Get), new { id = createdExhibit.Id }, createdExhibit);
        }

        /// <summary>
        /// Creates a new Exhibit by copying an existing Exhibit
        /// </summary>
        /// <remarks>
        /// Creates a new Exhibit from the specified existing Exhibit
        /// <para />
        /// Requires the CreateExhibits permission, and either the ViewExhibits permission or ViewExhibit on the Exhibit
        /// </remarks>
        /// <param name="id">The ID of the Exhibit to be copied</param>
        /// <param name="ct"></param>
        [HttpPost("exhibits/{id}/copy")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.Created)]
        [SwaggerOperation(OperationId = "copyExhibit")]
        public async Task<IActionResult> Copy(Guid id, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync([SystemPermission.CreateExhibits], ct) ||
               !await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ViewExhibits], [ExhibitPermission.ViewExhibit], ct))
                throw new ForbiddenException();

            var createdExhibit = await _exhibitService.CopyAsync(id, ct);
            return CreatedAtAction(nameof(this.Get), new { id = createdExhibit.Id }, createdExhibit);
        }

        /// <summary>
        /// Updates an Exhibit
        /// </summary>
        /// <remarks>
        /// Updates an Exhibit with the attributes specified.
        /// The ID from the route MUST MATCH the ID contained in the exhibit parameter
        /// <para />
        /// Requires the EditExhibits permission, or EditExhibit on the Exhibit
        /// </remarks>
        /// <param name="id">The Id of the Exhibit to update</param>
        /// <param name="exhibit">The updated Exhibit values</param>
        /// <param name="ct"></param>
        [HttpPut("exhibits/{id}")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "updateExhibit")]
        public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] ExhibitEdit exhibit, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.EditExhibits], [ExhibitPermission.EditExhibit], ct))
                throw new ForbiddenException();

            var updatedExhibit = await _exhibitService.UpdateAsync(id, exhibit, ct);
            return Ok(updatedExhibit);
        }

        /// <summary>
        /// Updates an Exhibit's current move and inject
        /// </summary>
        /// <remarks>
        /// Updates an Exhibit with the move and inject numbers specified.
        /// </remarks>
        /// <param name="id">The Id of the Exhibit to update</param>
        /// <param name="move">The move value to set</param>
        /// <param name="inject">The inject value to set</param>
        /// <param name="ct"></param>
        [HttpPut("exhibits/{id}/move/{move}/inject/{inject}")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "setExhibitMoveAndInject")]
        public async Task<IActionResult> setExhibitMoveAndInject([FromRoute] Guid id, int move, int inject, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ManageExhibits], [ExhibitPermission.ManageExhibit], ct))
                throw new ForbiddenException();

            var updatedExhibit = await _exhibitService.SetMoveAndInjectAsync(id, move, inject, ct);
            return Ok(updatedExhibit);
        }

        /// <summary>
        /// Advances an Exhibit to the next move/inject
        /// </summary>
        /// <remarks>
        /// Looks at all articles for unique moves and injects, sorts by move then inject,
        /// finds the current position, and advances to the next higher inject or
        /// the next higher move if at the highest inject for the current move.
        /// Returns an error if already at the last move/inject.
        /// </remarks>
        /// <param name="id">The Id of the Exhibit to advance</param>
        /// <param name="ct"></param>
        [HttpPut("exhibits/{id}/advance")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.OK)]
        [ProducesResponseType(typeof(ProblemDetails), (int)HttpStatusCode.BadRequest)]
        [SwaggerOperation(OperationId = "advanceExhibit")]
        public async Task<IActionResult> AdvanceExhibit([FromRoute] Guid id, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ManageExhibits], [ExhibitPermission.ManageExhibit], ct))
                throw new ForbiddenException();

            var updatedExhibit = await _exhibitService.AdvanceAsync(id, ct);
            if (updatedExhibit == null)
                return BadRequest(new ProblemDetails
                {
                    Title = "Cannot advance.",
                    Detail = "Already at the last move/inject. There are no further moves or injects to advance to.",
                    Status = (int)HttpStatusCode.BadRequest
                });

            return Ok(updatedExhibit);
        }

        /// <summary>
        /// Deletes an Exhibit
        /// </summary>
        /// <remarks>
        /// Deletes an Exhibit with the specified id
        /// <para />
        /// Requires the ManageExhibits permission, or ManageExhibit on the Exhibit
        /// </remarks>
        /// <param name="id">The id of the Exhibit to delete</param>
        /// <param name="ct"></param>
        [HttpDelete("exhibits/{id}")]
        [ProducesResponseType((int)HttpStatusCode.NoContent)]
        [SwaggerOperation(OperationId = "deleteExhibit")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ManageExhibits], [ExhibitPermission.ManageExhibit], ct))
                throw new ForbiddenException();

            await _exhibitService.DeleteAsync(id, ct);
            return NoContent();
        }

        /// <summary> Upload a json Exhibit file </summary>
        /// <param name="form"> The files to upload and their settings </param>
        /// <param name="ct"></param>
        [HttpPost("exhibits/json")]
        [ProducesResponseType(typeof(Exhibit), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "uploadJsonFiles")]
        public async Task<IActionResult> UploadJsonAsync([FromForm] FileForm form, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync([SystemPermission.CreateExhibits], ct))
                throw new ForbiddenException();

            var result = await _exhibitService.UploadJsonAsync(form, ct);
            return Ok(result);
        }

        /// <summary> Download a Exhibit by id as json file </summary>
        /// <param name="id"> The id of the exhibit </param>
        /// <param name="ct"></param>
        [HttpGet("exhibits/{id}/json")]
        [ProducesResponseType(typeof(FileResult), (int)HttpStatusCode.OK)]
        [SwaggerOperation(OperationId = "downloadJson")]
        public async Task<IActionResult> DownloadJsonAsync(Guid id, CancellationToken ct)
        {
            if (!await _authorizationService.AuthorizeAsync<Exhibit>(id, [SystemPermission.ManageExhibits], [ExhibitPermission.ManageExhibit], ct))
                throw new ForbiddenException();

            (var stream, var fileName) = await _exhibitService.DownloadJsonAsync(id, ct);

            // If this is wrapped in an Ok, it throws an exception
            return File(stream, "application/octet-stream", fileName);
        }

        private void AddPermissions(IEnumerable<Exhibit> list)
        {
            foreach (var item in list)
            {
                AddPermissions(item);
            }
        }

        private void AddPermissions(Exhibit item)
        {
            item.ExhibitPermissions =
            _authorizationService.GetExhibitPermissions(item.Id).Select((m) => m.ToString())
            .Concat(_authorizationService.GetSystemPermissions().Select((m) => m.ToString()));
        }

    }
}
